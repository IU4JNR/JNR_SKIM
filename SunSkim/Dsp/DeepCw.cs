using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace SunSkim.Dsp;

// DeepCW neural CW decoder (model and reference decoder by e04, MIT licence: https://github.com/e04/deepcw-engine).
// This file holds everything around the network that does not need the ONNX runtime: the spectrogram front end,
// the CTC posterior stitching and the per-channel stream. The runtime itself is behind IDeepCwModel.

/// <summary>The neural network: spectrogram frames x 65 bins in, log probabilities (frames/2 x 42 classes) out.</summary>
public interface IDeepCwModel
{
    /// <summary>spec: frames * 65 floats (row = one time frame). Returns ((frames - 1) / 2 + 1) * 42 floats.</summary>
    float[] Run(float[] spec, int frames);
}

public static class DeepCw
{
    public const int SampleRate = 3200;
    public const int FftLength = 256;
    public const int HopLength = 48;
    public const int OutputStride = 2;
    public const int Bins = 65;
    public const int FirstBin = 32;             // 400 Hz at 12.5 Hz per bin
    public const int Classes = 42;
    /// <summary>Moving average of the time one window takes on a worker thread (ms).</summary>
    public static volatile float AvgJobMsF;
    public static double AvgJobMs { get => AvgJobMsF; set => AvgJobMsF = (float)value; }
    public const int Blank = 41;
    public const double ToneHz = 800;           // a channel is mixed to this audio frequency (bin FirstBin + 32)
    public const int ToneBin = 32;              // index of the tone inside the 65 bins
    public const string Chars = ",./0123456789?ABCDEFGHIJKLMNOPQRSTUVWXYZ ";
    public const int SpaceIndex = 40;

    /// <summary>Set by the application once the network is loaded; null = DeepCW not available.</summary>
    public static IDeepCwModel? Model;
    /// <summary>Why the network could not be loaded (shown in the status line).</summary>
    public static string? LoadError;
    public static bool Available => Model != null;
}

/// <summary>Audio at 3200 Hz to the normalised spectrogram the network expects.</summary>
public sealed class DeepCwFrontEnd
{
    private readonly Fft _fft = new(DeepCw.FftLength);
    private readonly float[] _win = new float[DeepCw.FftLength];
    private readonly float[] _re = new float[DeepCw.FftLength], _im = new float[DeepCw.FftLength];
    private uint _rng = 0x9E3779B9;

    public DeepCwFrontEnd()
    {
        for (int i = 0; i < _win.Length; i++) _win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / DeepCw.FftLength));
    }

    private double NextUniform()
    {
        _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
        return (_rng + 0.5) / 4294967296.0;
    }

    /// <summary>Frame count for n samples (reflect padded by FftLength/2 on both sides).</summary>
    public static int FrameCount(int n) => n < DeepCw.FftLength ? 0 : 1 + n / DeepCw.HopLength;

    /// <summary>
    /// halfBins &lt; 0: reference behaviour, noise level from the whole 400-1200 Hz range (q90).
    /// halfBins &gt;= 0: only the bins within +/- halfBins of the tone are real; the others (neighbouring stations and the
    /// filter skirts) are replaced by synthetic noise, and the noise level comes from the median of the real bins.
    /// </summary>
    public float[] Compute(float[] audio, int offset, int length, int halfBins, out int frames)
    {
        frames = FrameCount(length);
        if (frames == 0) return Array.Empty<float>();
        int pad = DeepCw.FftLength / 2;
        var spec = new float[frames * DeepCw.Bins];
        for (int f = 0; f < frames; f++)
        {
            int start = f * DeepCw.HopLength;
            for (int k = 0; k < DeepCw.FftLength; k++)
            {
                int p = start + k - pad;                       // index into the unpadded signal
                if (p < 0) p = -p;                             // numpy "reflect"
                else if (p >= length) p = 2 * (length - 1) - p;
                _re[k] = audio[offset + p] * _win[k];
                _im[k] = 0;
            }
            _fft.Forward(_re, _im);
            int o = f * DeepCw.Bins;
            for (int b = 0; b < DeepCw.Bins; b++)
            {
                int k = DeepCw.FirstBin + b;
                spec[o + b] = MathF.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
            }
        }

        int lo = 0, hi = DeepCw.Bins;           // real bins [lo, hi)
        double q = 0.9;
        if (halfBins >= 0) { lo = Math.Max(0, DeepCw.ToneBin - halfBins); hi = Math.Min(DeepCw.Bins, DeepCw.ToneBin + halfBins + 1); q = 0.5; }
        int count = frames * (hi - lo);
        var flat = new float[count];
        int n = 0;
        for (int f = 0; f < frames; f++)
            for (int b = lo; b < hi; b++) flat[n++] = spec[f * DeepCw.Bins + b];
        Array.Sort(flat);
        double rayleigh = Math.Sqrt(-2.0 * Math.Log(1.0 - q));
        double noise = Math.Max(Math.Max(flat[(int)Math.Floor(q * (count - 1))] / rayleigh, flat[count - 1] * 1e-3), 1e-5);
        float inv = (float)(1.0 / noise);
        for (int f = 0; f < frames; f++)
        {
            int o = f * DeepCw.Bins;
            for (int b = 0; b < DeepCw.Bins; b++)
            {
                if (b >= lo && b < hi) spec[o + b] = MathF.Log(1f + spec[o + b] * inv);
                else spec[o + b] = (float)Math.Log(1.0 + Math.Sqrt(-2.0 * Math.Log(NextUniform())));   // Rayleigh noise, unit scale
            }
        }
        return spec;
    }
}

/// <summary>Port of the PosteriorStitcher of the DeepCW reference decoder: overlapping windows are averaged
/// in the log domain and text is committed only where the result is settled.</summary>
public sealed class DeepCwStitcher
{
    private const double LeftContextSec = 4.0, LeftRampSec = 2.0;
    private readonly double _rightRampSec;
    private const int DilationFrames = 1, WordBoundaryBlankHops = 134;
    private const float MinViewWeight = 1e-3f, UncoveredLogProb = -30f;

    public readonly int HopLen = DeepCw.HopLength * DeepCw.OutputStride;
    private readonly double _fps;
    private readonly int _maxSegmentSamples, _leftContextFrames, _freezeGuardFrames, _wordBoundaryFrames;

    private int _rowBase;
    private float[] _sums = new float[0];
    private float[] _weights = new float[0];
    private int _rows;
    private int _coveredEnd, _frozenEnd, _committedEnd;
    private int _prevSymbol;   // 0 none, 1 char, 2 space
    private int _blankFrames;
    private bool _hasCommitted;

    /// <param name="freezeGuardSec">text is committed this long before the end of the newest window (reference: 2 s)</param>
    /// <param name="rightRampSec">length of the fade at the right edge of a window (reference: 1 s)</param>
    public DeepCwStitcher(double maxSegmentSec = 12.0, double freezeGuardSec = 2.0, double rightRampSec = 1.0)
    {
        _rightRampSec = rightRampSec;
        _fps = (double)DeepCw.SampleRate / HopLen;
        _maxSegmentSamples = (int)(maxSegmentSec * DeepCw.SampleRate);
        _leftContextFrames = (int)Math.Round(LeftContextSec * DeepCw.SampleRate / HopLen, MidpointRounding.ToEven);
        _freezeGuardFrames = (int)Math.Round(freezeGuardSec * DeepCw.SampleRate / HopLen, MidpointRounding.ToEven);
        _wordBoundaryFrames = (int)Math.Ceiling(WordBoundaryBlankHops / (double)DeepCw.OutputStride);
    }

    public int ContextStartFrame => Math.Max(0, _frozenEnd - _leftContextFrames);
    public int WindowStartFrame(int endSample) =>
        Math.Max(ContextStartFrame, (int)Math.Ceiling((endSample - _maxSegmentSamples) / (double)HopLen));
    public int CommittedEnd => _committedEnd;

    private static float Smooth(double v) { double t = Math.Clamp(v, 0, 1); return (float)(t * t * (3 - 2 * t)); }

    public void AddWindow(int startFrame, float[] logits, int frameCount, bool isFinal)
    {
        if (frameCount <= 0) { if (isFinal) _frozenEnd = _coveredEnd; return; }
        int endFrame = startFrame + frameCount;
        EnsureRows(endFrame);
        var lp = Dilated(logits, frameCount);
        for (int fr = Math.Max(0, _frozenEnd - startFrame); fr < frameCount; fr++)
        {
            double left = startFrame == 0 ? double.PositiveInfinity : fr / _fps;
            double right = isFinal ? double.PositiveInfinity : (frameCount - 1 - fr) / _fps;
            float w = Math.Max(MinViewWeight, Smooth(left / LeftRampSec) * Smooth(right / _rightRampSec));
            int row = startFrame + fr - _rowBase;
            for (int c = 0; c < DeepCw.Classes; c++) _sums[row * DeepCw.Classes + c] += w * lp[fr * DeepCw.Classes + c];
            _weights[row] += w;
        }
        _coveredEnd = Math.Max(_coveredEnd, endFrame);
        if (isFinal) _frozenEnd = _coveredEnd;
        else _frozenEnd = Math.Max(_frozenEnd, endFrame - _freezeGuardFrames);
    }

    private static void LogSoftmax(float[] a, int rowStart)
    {
        float peak = float.NegativeInfinity;
        for (int c = 0; c < DeepCw.Classes; c++) peak = Math.Max(peak, a[rowStart + c]);
        double sum = 0;
        for (int c = 0; c < DeepCw.Classes; c++) sum += Math.Exp(a[rowStart + c] - peak);
        float lse = peak + (float)Math.Log(sum);
        for (int c = 0; c < DeepCw.Classes; c++) a[rowStart + c] -= lse;
    }

    private static float[] Dilated(float[] logits, int n)
    {
        var lp = new float[n * DeepCw.Classes];
        Array.Copy(logits, lp, lp.Length);
        for (int i = 0; i < n; i++) LogSoftmax(lp, i * DeepCw.Classes);
        var d = new float[lp.Length];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < DeepCw.Classes; c++)
            {
                float m = float.NegativeInfinity;
                for (int j = Math.Max(0, i - DilationFrames); j <= Math.Min(n - 1, i + DilationFrames); j++) m = Math.Max(m, lp[j * DeepCw.Classes + c]);
                d[i * DeepCw.Classes + c] = c == DeepCw.Blank ? lp[i * DeepCw.Classes + c] : m;
            }
        for (int i = 0; i < n; i++) LogSoftmax(d, i * DeepCw.Classes);
        return d;
    }

    private void EnsureRows(int endFrame)
    {
        int missing = endFrame - _rowBase - _rows;
        if (missing <= 0) return;
        Array.Resize(ref _sums, (_rows + missing) * DeepCw.Classes);
        Array.Resize(ref _weights, _rows + missing);
        _rows += missing;
    }

    private void DropRowsBefore(int frame)
    {
        int drop = Math.Min(frame - _rowBase, _rows);
        if (drop <= 0) return;
        Array.Copy(_sums, drop * DeepCw.Classes, _sums, 0, (_rows - drop) * DeepCw.Classes);
        Array.Copy(_weights, drop, _weights, 0, _rows - drop);
        _rows -= drop; _rowBase += drop;
        Array.Resize(ref _sums, _rows * DeepCw.Classes);
        Array.Resize(ref _weights, _rows);
    }

    private readonly record struct Span(char Ch, int Start, int End);

    /// <summary>Text settled so far (null when nothing new) and the pending tail.</summary>
    public string? Take(bool final, out string pending, out bool prependSpace)
    {
        pending = ""; prependSpace = false;
        int startFrame = _committedEnd;
        int n = _coveredEnd - startFrame;
        if (n <= 0) return null;

        var scores = new float[n * DeepCw.Classes];
        for (int i = 0; i < n; i++)
        {
            int row = startFrame + i - _rowBase;
            for (int c = 0; c < DeepCw.Classes; c++)
                scores[i * DeepCw.Classes + c] = _weights[row] > 0 ? _sums[row * DeepCw.Classes + c] / _weights[row]
                                                                  : (c == DeepCw.Blank ? 0f : UncoveredLogProb);
        }
        var argmax = new int[n];
        for (int i = 0; i < n; i++)
        {
            int best = 0; float bv = float.NegativeInfinity;
            for (int c = 0; c < DeepCw.Classes; c++) { float v = scores[i * DeepCw.Classes + c]; if (v > bv) { bv = v; best = c; } }
            argmax[i] = best;
        }
        var idx = (int[])argmax.Clone();
        {   // blank runs long enough become word spaces
            int previous = _prevSymbol == 1 ? -2 : _prevSymbol == 2 ? DeepCw.SpaceIndex : -1;
            int frame = 0;
            while (frame < n)
            {
                if (idx[frame] != DeepCw.Blank) { previous = idx[frame]; frame++; continue; }
                int runStart = frame;
                while (frame < n && idx[frame] == DeepCw.Blank) frame++;
                int following = frame < n ? idx[frame] : -1;
                int runLen = frame - runStart + (runStart == 0 ? _blankFrames : 0);
                if (runLen >= _wordBoundaryFrames && previous != -1 && previous != DeepCw.SpaceIndex && following >= 0 && following != DeepCw.SpaceIndex)
                    for (int i = runStart; i < frame; i++) idx[i] = DeepCw.SpaceIndex;
            }
        }
        var spans = new List<Span>();
        int prevIdx = -1; int active = -1;
        for (int f = 0; f < n; f++)
        {
            int ix = idx[f];
            if (ix == DeepCw.Blank) { prevIdx = -1; active = -1; continue; }
            if (ix == prevIdx) { if (active >= 0) spans[active] = spans[active] with { End = f + startFrame }; continue; }
            prevIdx = ix;
            if (ix >= DeepCw.Chars.Length) { active = -1; continue; }
            spans.Add(new Span(DeepCw.Chars[ix], f + startFrame, f + startFrame));
            active = spans.Count - 1;
        }

        bool startsWord = !_hasCommitted || _prevSymbol == 2;
        int commitLimit = final ? int.MaxValue : _frozenEnd;
        int committedCount = 0;
        for (int i = 0; i < spans.Count; i++)
        {
            if (spans[i].End + 1 >= commitLimit) break;
            if (spans[i].Ch != ' ') committedCount = i + 1;
        }

        string? committed = null;
        if (committedCount > 0)
        {
            committed = LaneText(spans, 0, committedCount, startsWord, out prependSpace);
            _hasCommitted = true;
            _committedEnd = spans[committedCount - 1].End + 1;
            _prevSymbol = 1; _blankFrames = 0;
        }

        int firstNext = -1;
        for (int i = committedCount; i < spans.Count; i++) if (spans[i].Ch != ' ') { firstNext = i; break; }
        long releaseEnd = Math.Min(final ? _coveredEnd : _frozenEnd, firstNext >= 0 ? spans[firstNext].Start : int.MaxValue) - 1;
        int prevSym = _prevSymbol, blanks = _blankFrames;
        int fr2 = _committedEnd;
        while (fr2 < releaseEnd)
        {
            if (argmax[fr2 - startFrame] == DeepCw.SpaceIndex) { prevSym = 2; blanks = 0; } else blanks++;
            fr2++;
        }
        if (releaseEnd > _committedEnd) { _prevSymbol = prevSym; _blankFrames = blanks; _committedEnd = (int)releaseEnd; }
        DropRowsBefore(_committedEnd);

        var rest = new List<Span>();
        for (int i = committedCount; i < spans.Count; i++) if (spans[i].End >= _committedEnd) rest.Add(spans[i]);
        pending = LaneText(rest, 0, rest.Count, !_hasCommitted || _prevSymbol == 2, out _);
        return committed;
    }

    private static string LaneText(List<Span> spans, int from, int to, bool startsWord, out bool leadingSpace)
    {
        var sb = new StringBuilder();
        leadingSpace = startsWord;
        bool pendingSpace = false;
        for (int i = from; i < to; i++)
        {
            if (spans[i].Ch == ' ') { if (sb.Length == 0) leadingSpace = true; else pendingSpace = true; continue; }
            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
            sb.Append(spans[i].Ch);
        }
        return sb.ToString();
    }
}

/// <summary>
/// One CW channel seen by the network. The channelizer hands over its complex baseband (about 3 kS/s); this turns it
/// into 3200 Hz audio with the tone at 800 Hz, cuts a window every second, and a worker thread runs the network.
/// The text committed by the stitcher comes back through Drain().
/// </summary>
public sealed class DeepCwStream
{
    public const double MinSec = 2.0;
    /// <summary>Seconds between two windows of this stream (smaller = text sooner, more CPU).</summary>
    public double StepSec = 1.0;
    /// <summary>Half width, in 12.5 Hz bins, of the real spectrum the network sees around the channel.</summary>
    public int Half = HalfBins;
    /// <summary>Faster than the reference (2 s / 1 s): the text is settled sooner, with a few more late corrections.</summary>
    public static double FreezeGuardSec = 1.0, RightRampSec = 0.5;
    public static double WindowSec = 8.0;
    public static int HalfBins = 6;        // +/- 75 Hz around the channel

    private readonly double _ratio;                 // input samples per output sample
    private double _pos;                            // fractional read position between _prev and the next input
    private float _pr, _pi;
    private bool _havePrev;
    private long _outCount;                         // 3200 Hz samples produced so far
    private float[] _audio = new float[3200 * 16];
    private int _audioLen;
    private long _audioBase;                        // absolute sample index of _audio[0]
    private long _lastStepEnd;
    private double _phase;                          // mixer phase counter (output index mod 4)

    private readonly DeepCwStitcher _stitch;
    private readonly DeepCwFrontEnd _front = new();
    private volatile bool _busy;
    private readonly Queue<string> _out = new();
    public volatile bool Cancelled;

    public DeepCwStream(double inputRate, double windowSec = 8.0)
    {
        _ratio = inputRate / DeepCw.SampleRate;
        _stitch = new DeepCwStitcher(windowSec, FreezeGuardSec, RightRampSec);
    }

    /// <summary>Complex baseband sample (the channel is at 0 Hz).</summary>
    public void Push(float re, float im)
    {
        if (!_havePrev) { _pr = re; _pi = im; _havePrev = true; return; }
        // output sample k sits at input position k * ratio; _pos is measured from _prev
        while (_pos < 1.0)
        {
            float f = (float)_pos;
            float zr = _pr + (re - _pr) * f, zi = _pi + (im - _pi) * f;
            // tone at fs/4: multiply by exp(j*pi/2*n) -> Re(z * (1, j, -1, -j)[n])
            float a = ((_outCount & 3) switch { 0 => zr, 1 => -zi, 2 => -zr, _ => zi });
            if (_audioLen == _audio.Length) Array.Resize(ref _audio, _audio.Length * 2);
            _audio[_audioLen++] = a;
            _outCount++;
            _pos += _ratio;
        }
        _pos -= 1.0;
        _pr = re; _pi = im;
    }

    public bool Busy => _busy;

    /// <summary>Prepares a window when due. Returns a job for the worker or null.</summary>
    public Action? TryMakeJob(bool active)
    {
        if (_busy || Cancelled) return null;
        long total = _audioBase + _audioLen;
        if (!active)
        {
            // idle: keep only a short tail so that memory stays small
            long keepFrom = total - 12L * DeepCw.SampleRate;
            if (keepFrom > _audioBase) Trim(keepFrom);
            return null;
        }
        if (total < MinSec * DeepCw.SampleRate || total - _lastStepEnd < StepSec * DeepCw.SampleRate) return null;
        int endSample = (int)Math.Min(int.MaxValue - 1, total);
        int startFrame = _stitch.WindowStartFrame(endSample);
        long startSample = (long)startFrame * _stitch.HopLen;
        if (startSample < _audioBase) { startFrame = (int)((_audioBase + _stitch.HopLen - 1) / _stitch.HopLen); startSample = (long)startFrame * _stitch.HopLen; }
        int len = (int)(total - startSample);
        if (len < DeepCw.FftLength) return null;
        var win = new float[len];
        Array.Copy(_audio, (int)(startSample - _audioBase), win, 0, len);
        long ctx = (long)_stitch.ContextStartFrame * _stitch.HopLen;
        if (ctx > _audioBase) Trim(ctx);
        _lastStepEnd = total;
        _busy = true;
        int sf = startFrame;
        return () => RunJob(win, sf);
    }

    private void Trim(long newBase)
    {
        int drop = (int)Math.Min(_audioLen, newBase - _audioBase);
        if (drop <= 0) return;
        Array.Copy(_audio, drop, _audio, 0, _audioLen - drop);
        _audioLen -= drop; _audioBase += drop;
    }

    private void RunJob(float[] win, int startFrame)
    {
        try
        {
            var model = DeepCw.Model;
            if (model == null || Cancelled) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var spec = _front.Compute(win, 0, win.Length, Half, out int frames);
            if (frames == 0) return;
            var logits = model.Run(spec, frames);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            DeepCw.AvgJobMs = DeepCw.AvgJobMs <= 0 ? ms : 0.95 * DeepCw.AvgJobMs + 0.05 * ms;
            int outFrames = (frames - 1) / DeepCw.OutputStride + 1;
            _stitch.AddWindow(startFrame, logits, outFrames, false);
            string? text = _stitch.Take(false, out _, out bool lead);
            if (!string.IsNullOrEmpty(text))
                lock (_out) _out.Enqueue((lead ? " " : "") + text);
        }
        catch (Exception) { /* a failed window is skipped */ }
        finally { _busy = false; }
    }

    /// <summary>Text committed since the last call.</summary>
    public string? Drain()
    {
        lock (_out)
        {
            if (_out.Count == 0) return null;
            var sb = new StringBuilder();
            while (_out.Count > 0) sb.Append(_out.Dequeue());
            return sb.ToString();
        }
    }

    // ---- for tests: run one window synchronously ----
    internal string RunSync(float[] audio, int endSample, bool final = false)
    {
        int startFrame = _stitch.WindowStartFrame(endSample);
        int start = startFrame * _stitch.HopLen;
        var win = new float[endSample - start];
        Array.Copy(audio, start, win, 0, win.Length);
        var spec = _front.Compute(win, 0, win.Length, HalfBins, out int frames);
        var logits = DeepCw.Model!.Run(spec, frames);
        _stitch.AddWindow(startFrame, logits, (frames - 1) / DeepCw.OutputStride + 1, final);
        string? t = _stitch.Take(final, out _, out bool lead);
        return string.IsNullOrEmpty(t) ? "" : (lead ? " " : "") + t;
    }
}

/// <summary>Background threads that run the windows prepared by the streams.</summary>
public sealed class DeepCwWorker
{
    private readonly Queue<Action> _q = new();
    private readonly object _l = new();
    private readonly List<Thread> _threads = new();
    private volatile bool _stop;

    public DeepCwWorker(int threads)
    {
        for (int i = 0; i < Math.Max(1, threads); i++)
        {
            var t = new Thread(Loop) { IsBackground = true, Name = "DeepCW-" + i, Priority = ThreadPriority.BelowNormal };
            _threads.Add(t); t.Start();
        }
    }

    public int Pending { get { lock (_l) return _q.Count; } }

    public void Submit(Action a)
    {
        lock (_l) { _q.Enqueue(a); Monitor.Pulse(_l); }
    }

    private void Loop()
    {
        while (!_stop)
        {
            Action? a;
            lock (_l)
            {
                while (_q.Count == 0 && !_stop) Monitor.Wait(_l);
                if (_stop) return;
                a = _q.Dequeue();
            }
            try { a(); } catch { }
        }
    }

    public void Stop() { _stop = true; lock (_l) Monitor.PulseAll(_l); }
}
