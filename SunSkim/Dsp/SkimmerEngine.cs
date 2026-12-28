using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SunSkim.Dsp;

public enum DecodeMode { Cw, Rtty, Both }
public enum SigMode { Cw, Rtty }

public sealed class SkimChannel
{
    public int Id;
    public SigMode Mode;
    public double FreqHz;      // CW: carrier, RTTY: mark
    public double SpaceHz;     // RTTY only
    public double SnrDb;
    public double Created, LastPeak, LastChar = -1, FiveNnAt = double.NegativeInfinity;
    public bool RttyConfirmed;
    public bool Duplicate;        // same call as a stronger nearby channel: to be removed
    public int FskScore;          // CW channel that looks like one tone of an RTTY pair
    public bool FskSuspect => FskScore >= 6;
    internal readonly StringBuilder Text = new();
    internal Channelizer A = null!;
    internal Channelizer? B;
    internal CwDecoder? Cw;
    internal DeepCwStream? Deep;       // neural decoder of this channel (null = classic decoder only)
    internal RttyDecoder? Rtty;
    internal readonly TextAnalyzer Ta = new();
    internal readonly StringBuilder Word = new();
    internal double WordLastT;
    /// <summary>Outside the current decode range (zoom): kept, not decoded, not shown.</summary>
    internal bool Outside;
    internal double OutSince;
    internal float[] BufA = Array.Empty<float>(), BufB = Array.Empty<float>();
    public string? Callsign => Ta.Callsign;
    public string? PreviousCallsign => Ta.PreviousCallsign;
    public double Wpm => Cw?.Wpm ?? 45.45;
    internal double FastAcc, FastLastT = -1;
    /// <summary>The speed has stayed above max for FastHoldSec of keying: noise, not a station. A single wild reading
    /// (weak signal, two stations on the same frequency) does not count, and neither does the time the station is
    /// silent (listening): noise in the pauses drives the speed estimate up without any character being decoded.</summary>
    internal bool TooFast(double max, double now)
    {
        double dt = FastLastT < 0 ? 0 : Math.Clamp(now - FastLastT, 0, 2);
        FastLastT = now;
        if (Mode != SigMode.Cw || Wpm <= max) { FastAcc = 0; return false; }
        if (LastChar >= 0 && now - LastChar <= 2) FastAcc += dt;     // only while characters are being decoded
        return FastAcc >= SkimmerEngine.FastHoldSec;
    }
    /// <summary>The call last seen calling CQ / TEST / QRZ on this channel (sticky).</summary>
    internal string? CqCall;
}

public readonly record struct ChannelView(
    int Id, SigMode Mode, double FreqHz, double SnrDb, double Wpm, string Text, string? Callsign,
    double FiveNnAgo, double LastCharAgo, bool Visible, bool Cq = false, bool TooFast = false, string? Candidate = null);

public sealed class SpectrumFrame
{
    public float[] Db = Array.Empty<float>();  // index 0 = -fs/2
    public double CenterHz;
    public double BinHz;
    public float NoiseDb;
}

/// <summary>Multi-channel CW/RTTY skimmer working on a complex IQ stream.</summary>
/// <summary>What a slice window shows.</summary>
public sealed record SliceView(string Name, double FreqHz, double TargetHz, double SnrDb, double Wpm, string Text, double FiveNnAgo, bool Outside);

public sealed class SkimmerEngine
{
    private readonly object _lock = new();

    // ---- configuration (written by UI/TCI threads) ----
    public double DdsHz { get; set; }
    public double VfoAHz { get; set; }
    public double VfoBHz { get; set; }
    public bool Split { get; set; }
    public int SplitOffsetHz { get; set; } = 500;
    public int SplitBwHz { get; set; } = 2000;
    public int SpanHz { get; set; }              // non-split span around VFO A, 0 = whole IQ band
    public DecodeMode Mode { get; set; } = DecodeMode.Cw;
    public double ThresholdDb { get; set; } = 10;
    public int MaxChannels { get; set; } = 40;
    /// <summary>A signal above the threshold found no free decoder in the last scan (raise Max channels).</summary>
    public bool ChannelsFull { get; private set; }
    /// <summary>Weak channels given up for stronger new signals since the start.</summary>
    public int Evicted;
    /// <summary>dB a peak must stand above the spectrum 80-250 Hz beside it (on the cleaner side) to be a carrier.</summary>
    public double MinProminenceDb { get; set; } = 5;
    /// <summary>Peaks ignored because they sit on a broad signal (diagnostics).</summary>
    public long BroadPeaks;
    public double LingerSec { get; set; } = 20;
    /// <summary>How long a channel that has decoded a callsign is kept through a pause (the station listening):
    /// its label stays on the waterfall instead of vanishing after LingerSec and coming back once the call is
    /// decoded again. 0 = same as LingerSec.</summary>
    public double CallLingerSec { get; set; } = 60;
    public bool RttyReverse { get; set; }
    public int CallRepeats { get; set; } = 2;
    public double CwBandwidthHz { get; set; } = 100;     // CW channel filter width
    public double RttyBandwidthHz { get; set; } = 80;    // per-tone filter width
    public double MinSnrDb { get; set; } = 11;           // minimum SNR for a decoded character
    /// <summary>CW text comes from the DeepCW neural network instead of the classic decoder (new channels only).</summary>
    public bool UseDeepCw { get; set; }
    /// <summary>At most this many channels use the network at the same time (the others use the classic decoder).</summary>
    public int DeepCwMaxChannels { get; set; } = 24;
    private bool _usedDeep;
    private DeepCwWorker? _worker;
    public int GhostFilter { get; set; } = 1;            // 0 off, 1 normal, 2 strong (call required)
    public bool UseBandLimits { get; set; } = true;
    public List<(double lo, double hi)> CwSegments { get; set; } = new();
    public List<(double lo, double hi)> RttySegments { get; set; } = new();
    public Func<string, bool>? IsKnownCall { get; set; }  // MASTER.DTA lookup
    public bool OnlyKnownCalls { get; set; }
    /// <summary>Optional: the call's prefix belongs to a real country (cty.dat).</summary>
    public Func<string, bool>? IsValidPrefix { get; set; }
    private bool IsCallWord(string w) => TextCleaner.LooksLikeCall(w) && (IsValidPrefix?.Invoke(w) ?? true);
    /// <summary>CW copies faster than this are noise, not a station: no spot.</summary>
    public const double DefaultMaxWpm = 44;
    /// <summary>Seconds the speed must stay above the limit before a station is treated as noise.</summary>
    public const double FastHoldSec = 8;
    public double MaxSpotWpm { get; set; } = DefaultMaxWpm;
    /// <summary>TEST mode: a call silent longer than this is hidden (0 = off).</summary>
    public double HideSilentSec { get; set; }

    private static readonly HashSet<string> CallingWords = new(StringComparer.Ordinal) { "CQ", "TEST", "QRZ", "CQTEST", "QRZ?" };

    /// <summary>
    /// Does the station call CQ / TEST / QRZ? The word may come before the call ("CQ TEST DE IU4JNR",
    /// "TEST IU4JNR") or after it ("IU4JNR TEST"). Once seen it stays true for that call.
    /// </summary>
    public static bool CallsCq(string text, string call)
    {
        var t = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < t.Length; i++)
        {
            if (t[i] != call) continue;
            // before: "CQ CQ DE IU4JNR", "TEST IU4JNR" (only CQ/TEST/QRZ/DE or the call itself in between)
            for (int j = i - 1; j >= Math.Max(0, i - 4); j--)
            {
                if (CallingWords.Contains(t[j])) return true;
                if (t[j] != "DE" && t[j] != call) break;
            }
            // after: "IU4JNR TEST", "IU4JNR IU4JNR CQ"
            for (int j = i + 1; j <= Math.Min(t.Length - 1, i + 3); j++)
            {
                if (CallingWords.Contains(t[j])) return true;
                if (t[j] != call) break;
            }
        }
        return false;
    }

    internal bool IsCalling(SkimChannel c)
    {
        if (c.Callsign == null) return false;
        if (c.CqCall == c.Callsign) return true;
        if (CallsCq(c.Text.ToString(), c.Callsign)) { c.CqCall = c.Callsign; return true; }
        return false;
    }

    /// <summary>Thread-safe check for one channel (used when the call is first found).</summary>
    public bool IsCallingCq(SkimChannel c) { lock (_lock) return IsCalling(c); }
    public double DuplicateCallHz { get; set; } = 200;
    /// <summary>Country filter: null = off; otherwise only calls it accepts are shown and spotted.</summary>
    public Func<string, bool>? CallAllowed { get; set; }
    public bool ShowUnknownWhenFiltered { get; set; }   // same call within this distance: keep the strongest (0 = off)

    private double _usedCwBw = -1, _usedRyBw = -1;

    // ---- slice decoders: one independent CW decoder per radio slice, following the slice frequency ----
    private sealed class SliceDec
    {
        public string Name = "";
        public double TargetHz, FreqHz, PrevTarget, SnrDb;
        public Channelizer? A;
        public CwDecoder? Cw;
        public DeepCwStream? Deep;
        public float[] Buf = Array.Empty<float>();
        public readonly StringBuilder Text = new();
        public readonly TextAnalyzer Ta = new();
        public double FiveNnAt = double.NegativeInfinity;
        public bool Outside;
        public double LastGoodT = double.NegativeInfinity;      // last time a signal above the DeepCW threshold was under the slice
        public readonly List<(double Hz, double T, string Text)> Memory = new();   // text of frequencies the VFO has left
    }
    /// <summary>Slice windows: below this signal-to-noise (dB) the network does not run and its text is dropped (no gibberish on noise).</summary>
    public double DeepCwMinSnrDb { get; set; } = 7;
    private readonly List<SliceDec> _sliceDecs = new();

    /// <summary>Slices to decode now (name, frequency in Hz). Slices that are not listed are dropped.</summary>
    public void SetSlices(IReadOnlyList<(string Name, double Hz)> list)
    {
        lock (_lock)
        {
            _sliceDecs.RemoveAll(d => { foreach (var x in list) if (x.Name == d.Name) return false; return true; });
            foreach (var (name, hz) in list)
            {
                SliceDec? d = null;
                foreach (var e in _sliceDecs) if (e.Name == name) { d = e; break; }
                if (d == null) { d = new SliceDec { Name = name, TargetHz = hz, FreqHz = hz, PrevTarget = hz }; _sliceDecs.Add(d); }
                d.TargetHz = hz;
            }
        }
    }

    public List<SliceView> SliceViews()
    {
        lock (_lock)
        {
            var l = new List<SliceView>(_sliceDecs.Count);
            foreach (var d in _sliceDecs)
            {
                string t = d.Text.Length > 1500 ? d.Text.ToString(d.Text.Length - 1500, 1500) : d.Text.ToString();
                l.Add(new SliceView(d.Name, d.FreqHz, d.TargetHz, d.SnrDb, d.Cw?.Wpm ?? 0, TextCleaner.Clean(t, IsCallWord), _time - d.FiveNnAt, d.Outside));
            }
            return l;
        }
    }

    private void BuildSlice(SliceDec d)
    {
        d.A = new Channelizer(_fs, Math.Clamp(CwBandwidthHz, 30, 1000) / 2);
        d.Cw = new CwDecoder(d.A.OutRate) { MinSnrDb = MinSnrDb };
        d.Ta.RepeatsRequired = CallRepeats;
        if (UseDeepCw && DeepCw.Available)
        {
            d.Deep = new DeepCwStream(d.A.Stage1Rate, DeepCwWindowSec);
            d.Deep.StepSec = 0.5;
            d.Deep.Half = 4;                 // +/- 50 Hz: a narrower ear than the channels, less of the neighbours
            d.A.Tap = d.Deep.Push;
            _worker ??= new DeepCwWorker(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
        }
        else d.Cw.CharDecoded += c => SliceChar(d, c);
        if (d.Deep != null) d.Deep.Half = 4;
    }

    private void SliceChar(SliceDec d, char c)
    {
        d.Text.Append(c);
        if (d.Text.Length > 4000) d.Text.Remove(0, 1500);
        d.Ta.Feed(c, out bool five, out _);
        if (five) { bool fresh = _time - d.FiveNnAt > 8.0; d.FiveNnAt = _time; if (fresh) try { SliceFiveNn?.Invoke(d.Name, d.TargetHz); } catch { } }
    }
    /// <summary>A slice decoder has read 5NN (slice name, VFO frequency). Raised on the DSP thread.</summary>
    public event Action<string, double>? SliceFiveNn;

    /// <summary>The VFO jumped: the text of the old frequency goes away (kept in a short memory) and the text of the QSO
    /// that is on the new frequency, if there is one, takes its place.</summary>
    private void ResetSlice(SliceDec d, double oldHz)
    {
        string old = d.Text.ToString().Trim();
        if (old.Length > 0) d.Memory.Add((oldHz, _time, old));
        d.Memory.RemoveAll(m => _time - m.T > 900);
        while (d.Memory.Count > 8) d.Memory.RemoveAt(0);
        d.Text.Clear();
        string seed = "";
        double bestDf = 60;
        foreach (var c in _channels)
        {
            double df = Math.Abs(c.FreqHz - d.TargetHz);
            if (c.Mode == SigMode.Cw && df <= bestDf && c.Text.Length > 0) { bestDf = df; seed = c.Text.ToString().Trim(); }
        }
        if (seed.Length == 0)
        {
            bestDf = 100;
            foreach (var m in d.Memory)
            {
                double df = Math.Abs(m.Hz - d.TargetHz);
                if (df <= bestDf) { bestDf = df; seed = m.Text; }
            }
        }
        if (seed.Length > 0) d.Text.Append(seed).Append(' ');
        d.FiveNnAt = double.NegativeInfinity;
        d.LastGoodT = double.NegativeInfinity;
        if (d.Deep != null && d.A != null)
        {
            d.Deep.Cancelled = true;
            d.Deep = new DeepCwStream(d.A.Stage1Rate, DeepCwWindowSec);
            d.Deep.StepSec = 0.5;
            d.Deep.Half = 4;                 // +/- 50 Hz: a narrower ear than the channels, less of the neighbours
            d.A.Tap = d.Deep.Push;
        }
    }

    private void RunSlices(float[] iq, int nComplex)
    {
        foreach (var d in _sliceDecs)
        {
            if (d.A == null) BuildSlice(d);
            d.Outside = Math.Abs(d.FreqHz - DdsHz) > _fs * 0.45;
            if (d.Outside) continue;
            int need = nComplex / d.A!.TotalDecimation + 4;
            if (d.Buf.Length < need) d.Buf = new float[need];
            d.A.SetOffset(d.FreqHz - DdsHz);
            int nd = d.A.Process(iq, nComplex, d.Buf);
            for (int k = 0; k < nd; k++) d.Cw!.Process(d.Buf[k]);
            if (d.Deep != null)
            {
                var w = _worker;
                if (w != null && !d.Deep.Busy && w.Pending < 16)
                {
                    var job = d.Deep.TryMakeJob(_time - d.LastGoodT <= 3.0);
                    if (job != null) w.Submit(job);
                }
                string? text = d.Deep.Drain();
                if (text != null && _time - d.LastGoodT <= 4.0) foreach (char c in text) SliceChar(d, c);   // nothing above the threshold: no text
            }
        }
    }

    /// <summary>Every detection frame: a slice follows the strongest peak within +/-75 Hz of its VFO, else stays on the VFO.</summary>
    private void UpdateSlices(int n, float noise, double thrKeep, double dds)
    {
        foreach (var d in _sliceDecs)
        {
            if (Math.Abs(d.TargetHz - d.PrevTarget) > 150) { double oldHz = d.FreqHz; d.FreqHz = d.TargetHz; ResetSlice(d, oldHz); }
            d.PrevTarget = d.TargetHz;
            int k0 = (int)Math.Round((d.TargetHz - 75 - dds) / _binHz) + n / 2, k1 = (int)Math.Round((d.TargetHz + 75 - dds) / _binHz) + n / 2;
            k0 = Math.Clamp(k0, 1, n - 2); k1 = Math.Clamp(k1, 1, n - 2);
            double desired = d.TargetHz, snr = 0;
            if (k1 > k0)
            {
                int best = -1; float bh = 0;
                int dc = (int)Math.Ceiling(40.0 / _binHz);
                for (int k = k0; k <= k1; k++)
                    if (Math.Abs(k - n / 2) > dc && _hold[k] > bh) { bh = _hold[k]; best = k; }
                if (best >= 0)
                {
                    snr = 10 * Math.Log10(bh / noise);
                    if (snr >= thrKeep - 3)
                    {
                        desired = dds + (best - n / 2) * _binHz;
                        // stay on the signal already followed while it is still within 3 dB of the strongest one (no hopping in a pile-up)
                        int kc = Math.Clamp((int)Math.Round((d.FreqHz - dds) / _binHz) + n / 2, 1, n - 2);
                        if (kc >= k0 && kc <= k1 && Math.Abs(kc - n / 2) > (int)Math.Ceiling(40.0 / _binHz))
                        {
                            float hc = Math.Max(_hold[kc], Math.Max(_hold[kc - 1], _hold[kc + 1]));
                            if (hc * 2f >= bh) desired = d.FreqHz;
                        }
                    }
                }
            }
            if (Math.Abs(desired - d.FreqHz) > 8) d.FreqHz = desired;
            d.SnrDb = snr;
            if (snr >= DeepCwMinSnrDb) d.LastGoodT = _time;
        }
    }

    // ---- DX watch: in split the DX station transmits on VFO A, outside the decode window.
    // One extra CW decoder listens there only to read its callsign (no spots, no 5NN).
    private SkimChannel? _dx;
    private double _dxVfo;
    private volatile string? _dxCall;
    /// <summary>Callsign decoded on VFO A while split is on (null = not read yet).</summary>
    public string? DxCallsign => _dxCall;
    public double DxFreqHz { get; private set; }

    public event Action<SkimChannel>? CallsignFound;   // raised on DSP thread, inside lock
    /// <summary>A channel that had decoded a callsign was removed (call, frequency, reason): for the spot log.</summary>
    public event Action<string, double, string>? ChannelDropped;
    private void Dropped(SkimChannel ch, string why)
    {
        if (ch.Callsign != null) try { ChannelDropped?.Invoke(ch.Callsign, ch.FreqHz, why); } catch { }
    }
    public event Action<SkimChannel>? FiveNnFound;
    public event Action<SpectrumFrame>? Spectrum;       // raised on DSP thread, outside lock

    public int SampleRate => _fs;
    public double Now => _time;

    private int _fs;
    private double _time;
    private Fft? _fft;
    private int _n, _hop, _fifoPos, _sinceFft;
    private float[] _fifo = Array.Empty<float>();
    private float[] _win = Array.Empty<float>(), _re = Array.Empty<float>(), _im = Array.Empty<float>();
    private float[] _p = Array.Empty<float>(), _avg = Array.Empty<float>(), _hold = Array.Empty<float>(), _sm = Array.Empty<float>();
    private double _binHz;
    private bool _avgInit;
    private readonly List<SkimChannel> _channels = new();
    private readonly List<(double f, double until)> _blacklist = new();
    private readonly List<(double f, double until, string call)> _dupBlock = new();
    private int _nextId = 1;
    private float _noiseDb;
    private readonly List<SpectrumFrame> _pendingFrames = new();

    public (double lo, double hi) GetDecodeRange()
    {
        double fs = _fs > 0 ? _fs : 48000;
        double dds = DdsHz;
        double vfo = VfoAHz > 0 ? VfoAHz : dds;
        double bandLo = dds - fs * 0.45, bandHi = dds + fs * 0.45;
        double lo, hi;
        if (Split) { lo = vfo + SplitOffsetHz; hi = lo + SplitBwHz; }
        else if (SpanHz > 0) { lo = vfo - SpanHz / 2.0; hi = vfo + SpanHz / 2.0; }
        else { lo = bandLo; hi = bandHi; }
        lo = Math.Max(lo, bandLo); hi = Math.Min(hi, bandHi);
        if (hi < lo) hi = lo;
        return (lo, hi);
    }

    public void Clear()
    {
        lock (_lock) { _channels.Clear(); _blacklist.Clear(); _dupBlock.Clear(); _dx = null; _dxCall = null; }
    }

    public List<ChannelView> Snapshot()
    {
        lock (_lock)
        {
            var list = new List<ChannelView>(_channels.Count);
            foreach (var c in _channels)
            {
                if (c.Duplicate) continue;
                bool visible = c.Mode == SigMode.Cw ? ((c.Wpm < 60 || c.Callsign != null) && c.Text.Length > 0 && !c.FskSuspect) : (Mode == DecodeMode.Rtty || c.RttyConfirmed) && c.Text.Length > 0;
                string? cand = c.Callsign == null ? c.Ta.Candidate : null;
                if (GhostFilter >= 2 && c.Callsign == null && cand == null) visible = false;
                if (visible && !Allowed(c)) visible = false;
                if (c.Outside) visible = false;
                bool tooFast = c.TooFast(MaxSpotWpm, _time);
                if (c.Callsign != null && tooFast) visible = false;   // too fast for a while: noise, deleted
                double fiveAgo = FiveNnAllowed(c.FreqHz) ? _time - c.FiveNnAt : double.PositiveInfinity;
                double charAgo = c.LastChar < 0 ? double.PositiveInfinity : _time - c.LastChar;
                if (HideSilentSec > 0 && c.Callsign != null && charAgo > HideSilentSec) visible = false;
                list.Add(new ChannelView(c.Id, c.Mode, c.FreqHz, c.SnrDb, c.Wpm, c.Text.ToString(), c.Callsign,
                    fiveAgo, charAgo, visible, IsCalling(c), tooFast, cand));
            }
            return list;
        }
    }

    private void Reset(int fs)
    {
        _fs = fs;
        int n = 1024;
        while (n < fs / 6) n <<= 1;
        _n = n; _hop = n / 2;
        _fft = new Fft(n);
        _fifo = new float[2 * n * 2];
        _fifoPos = 0; _sinceFft = 0;
        _win = new float[n];
        for (int i = 0; i < n; i++) _win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
        _re = new float[n]; _im = new float[n];
        _p = new float[n]; _avg = new float[n]; _hold = new float[n]; _sm = new float[n];
        _binHz = (double)fs / n;
        _avgInit = false;
        _channels.Clear();
        _sliceDecs.Clear();
        _dx = null;
    }

    /// <summary>Feed interleaved IQ (I,Q,I,Q...) samples.</summary>
    public void ProcessIq(float[] iq, int nComplex, int fs)
    {
        lock (_lock)
        {
            if (fs != _fs) Reset(fs);
            bool deepOn = UseDeepCw && DeepCw.Available;
            if (CwBandwidthHz != _usedCwBw || RttyBandwidthHz != _usedRyBw || deepOn != _usedDeep)
            {
                _usedCwBw = CwBandwidthHz; _usedRyBw = RttyBandwidthHz; _usedDeep = deepOn;
                foreach (var old in _channels) if (old.Deep != null) old.Deep.Cancelled = true;
                foreach (var old in _sliceDecs) if (old.Deep != null) old.Deep.Cancelled = true;
                _sliceDecs.Clear();
                _channels.Clear();
                _dx = null;
            }
            _time += (double)nComplex / fs;
            if (DdsHz <= 0) return;
            // never let NaN / infinite / absurd samples poison the detector
            for (int i = 0; i < 2 * nComplex; i++)
            {
                float v = iq[i];
                if (!float.IsFinite(v) || v > 1e9f || v < -1e9f) iq[i] = 0;
            }
            if (!Split)   // split off: no 5NN highlight survives
                foreach (var c in _channels) c.FiveNnAt = double.NegativeInfinity;

            // ---- detection FFT ----
            for (int i = 0; i < nComplex; i++)
            {
                // fifo holds two copies so that a contiguous window is always available
                int p = _fifoPos;
                _fifo[2 * p] = iq[2 * i]; _fifo[2 * p + 1] = iq[2 * i + 1];
                _fifo[2 * (p + _n)] = iq[2 * i]; _fifo[2 * (p + _n) + 1] = iq[2 * i + 1];
                _fifoPos = (p + 1) % _n;
                if (++_sinceFft >= _hop)
                {
                    _sinceFft = 0;
                    RunDetection();
                }
            }

            // ---- DX watch on VFO A ----
            if (_dx is { } dxc)
            {
                int need = nComplex / dxc.A.TotalDecimation + 4;
                if (dxc.BufA.Length < need) dxc.BufA = new float[need];
                dxc.A.SetOffset(dxc.FreqHz - DdsHz);
                int nd = dxc.A.Process(iq, nComplex, dxc.BufA);
                for (int k = 0; k < nd; k++) dxc.Cw!.Process(dxc.BufA[k]);
            }

            RunSlices(iq, nComplex);

            // ---- channel decoding ----
            foreach (var ch in _channels)
            {
                if (ch.Outside) continue;                       // zoomed out of view: paused
                int need = nComplex / ch.A.TotalDecimation + 4;
                if (ch.BufA.Length < need) ch.BufA = new float[need];
                ch.A.SetOffset(ch.FreqHz - DdsHz);
                int na = ch.A.Process(iq, nComplex, ch.BufA);
                if (ch.Mode == SigMode.Cw)
                {
                    for (int k = 0; k < na; k++) ch.Cw!.Process(ch.BufA[k]);
                    if (ch.Deep != null) PumpDeep(ch);
                }
                else
                {
                    if (ch.BufB.Length < need) ch.BufB = new float[need];
                    ch.B!.SetOffset(ch.SpaceHz - DdsHz);
                    int nb = ch.B.Process(iq, nComplex, ch.BufB);
                    int nn = Math.Min(na, nb);
                    for (int k = 0; k < nn; k++) ch.Rtty!.Process(ch.BufA[k], ch.BufB[k]);
                    if (!ch.RttyConfirmed && ch.Rtty!.SecondsOfData > 1.0 && ch.Rtty.Correlation < -0.3)
                        ch.RttyConfirmed = true;
                }
                if (ch.Word.Length > 0 && _time - ch.WordLastT > 2.5) FlushWord(ch);
            }
        }
        if (_pendingFrames.Count > 0)
        {
            SpectrumFrame[] frames;
            lock (_lock) { frames = _pendingFrames.ToArray(); _pendingFrames.Clear(); }
            foreach (var f in frames) Spectrum?.Invoke(f);
        }
    }

    private void RunDetection()
    {
        int n = _n;
        int start = _fifoPos; // oldest sample
        for (int i = 0; i < n; i++)
        {
            int j = start + i;
            _re[i] = _fifo[2 * j] * _win[i];
            _im[i] = _fifo[2 * j + 1] * _win[i];
        }
        _fft!.Forward(_re, _im);
        double hopSec = (double)_hop / _fs;
        float decay = (float)Math.Pow(10, -6.0 * hopSec / 10.0); // 6 dB/s peak hold decay
        for (int k = 0; k < n; k++)
        {
            int src = (k + n / 2) % n; // shift so index 0 = -fs/2
            float pw = _re[src] * _re[src] + _im[src] * _im[src] + 1e-30f;
            _p[k] = pw;
            _avg[k] = _avgInit ? 0.9f * _avg[k] + 0.1f * pw : pw;
            _sm[k] = _avgInit ? 0.5f * _sm[k] + 0.5f * pw : pw;   // short smoothing kills noise spikes
            _hold[k] = Math.Max(_sm[k], _hold[k] * decay);
        }
        _avgInit = true;

        var (lo, hi) = GetDecodeRange();
        double dds = DdsHz;
        int BinOf(double f) => (int)Math.Round((f - dds) / _binHz) + n / 2;
        int bLo = Math.Clamp(BinOf(lo), 1, n - 2), bHi = Math.Clamp(BinOf(hi), 1, n - 2);

        // local noise estimate: median of averaged spectrum around the window
        int nLo = Math.Clamp(BinOf(lo - 2000), (int)(n * 0.05), n - 2);
        int nHi = Math.Clamp(BinOf(hi + 2000), 1, (int)(n * 0.95));
        if (nHi - nLo < 64) { nLo = (int)(n * 0.05); nHi = (int)(n * 0.95); }
        var tmp = new float[nHi - nLo + 1];
        Array.Copy(_avg, nLo, tmp, 0, tmp.Length);
        Array.Sort(tmp);
        float noise = Math.Max(tmp[tmp.Length / 2], 1e-30f);
        _noiseDb = 10f * MathF.Log10(noise);

        // ---- peaks ----
        double thr = ThresholdDb, thrKeep = ThresholdDb - 4;
        int m = Math.Max(1, (int)Math.Ceiling(20.0 / _binHz));
        var peaks = new List<(double f, double snr)>();
        int dcGuard = (int)Math.Ceiling(40.0 / _binHz);
        // a CW carrier stands out from the spectrum 80-250 Hz beside it on at least one side; a "peak" on a broad
        // signal (SSB, wideband QRM, splatter) does not, and used to take decoders that never decoded anything
        int sNear = Math.Max(2, (int)Math.Round(80.0 / _binHz)), sFar = Math.Max(sNear + 2, (int)Math.Round(250.0 / _binHz));
        double SideDb(int k, int dir)
        {
            double sum = 0; int cnt = 0;
            for (int d = sNear; d <= sFar; d++) { int j = k + dir * d; if (j < 0 || j >= n) break; sum += _hold[j]; cnt++; }
            return cnt == 0 ? double.NegativeInfinity : 10 * Math.Log10(sum / cnt + 1e-30);
        }
        for (int k = bLo; k <= bHi; k++)
        {
            if (Math.Abs(k - n / 2) <= dcGuard) continue;
            float h = _hold[k];
            double snr = 10 * Math.Log10(h / noise);
            if (snr < thrKeep) continue;
            bool isMax = true;
            for (int j = Math.Max(0, k - m); j <= Math.Min(n - 1, k + m); j++)
                if (j != k && (_hold[j] > h || (_hold[j] == h && j < k))) { isMax = false; break; }
            if (!isMax) continue;
            double pkDb = 10 * Math.Log10(h);
            if (pkDb - Math.Min(SideDb(k, -1), SideDb(k, +1)) < MinProminenceDb) { BroadPeaks++; continue; }
            double a = 10 * Math.Log10(_hold[k - 1]), b = 10 * Math.Log10(h), c = 10 * Math.Log10(_hold[k + 1]);
            double den = a - 2 * b + c;
            double delta = den != 0 ? Math.Clamp(0.5 * (a - c) / den, -0.5, 0.5) : 0;
            peaks.Add((dds + (k + delta - n / 2) * _binHz, snr));
        }
        UpdateChannels(peaks, thr, thrKeep, lo, hi);
        UpdateDx(n, noise, thrKeep, dds);
        UpdateSlices(n, noise, thrKeep, dds);

        // spectrum for UI
        if (Spectrum != null && _pendingFrames.Count < 8)
        {
            var db = new float[n];
            for (int k = 0; k < n; k++) db[k] = 10f * MathF.Log10(_p[k]);
            _pendingFrames.Add(new SpectrumFrame { Db = db, CenterHz = dds, BinHz = _binHz, NoiseDb = _noiseDb });
        }
    }

    private void UpdateDx(int n, float noise, double thrKeep, double dds)
    {
        double vfo = VfoAHz;
        if (!Split || vfo <= 0) { _dx = null; _dxCall = null; return; }
        if (Math.Abs(vfo - _dxVfo) > 150) { _dx = null; _dxCall = null; _dxVfo = vfo; }   // new DX frequency
        int k0 = (int)Math.Round((vfo - 120 - dds) / _binHz) + n / 2, k1 = (int)Math.Round((vfo + 120 - dds) / _binHz) + n / 2;
        k0 = Math.Clamp(k0, 1, n - 2); k1 = Math.Clamp(k1, 1, n - 2);
        if (k1 <= k0) return;
        int best = -1; float bh = 0;
        for (int k = k0; k <= k1; k++)
            if (Math.Abs(k - n / 2) > (int)Math.Ceiling(40.0 / _binHz) && _hold[k] > bh) { bh = _hold[k]; best = k; }
        if (best < 0) return;
        double snr = 10 * Math.Log10(bh / noise);
        if (snr < thrKeep) return;
        double f = dds + (best - n / 2) * _binHz;
        if (_dx == null || Math.Abs(_dx.FreqHz - f) > 25)
        {
            var ch = new SkimChannel { Id = -1, Mode = SigMode.Cw, FreqHz = f, SnrDb = snr, Created = _time, LastPeak = _time };
            ch.A = new Channelizer(_fs, Math.Clamp(CwBandwidthHz, 30, 1000) / 2);
            ch.Cw = new CwDecoder(ch.A.OutRate) { MinSnrDb = MinSnrDb };
            SetupAnalyzer(ch);
            ch.Cw.CharDecoded += c => DxChar(ch, c);
            _dx = ch;
        }
        _dx.SnrDb = snr; _dx.LastPeak = _time;
        DxFreqHz = _dx.FreqHz;
    }

    private void DxChar(SkimChannel ch, char c)
    {
        if (c != ' ') { ch.Word.Append(c); if (ch.Word.Length < 14) return; }
        if (ch.Word.Length == 0) return;
        string w = ch.Word.ToString();
        ch.Word.Clear();
        if (GhostFilter > 0 && !PlausibleWord(w)) return;
        ch.Text.Append(w).Append(' ');
        if (ch.Text.Length > 200) ch.Text.Remove(0, ch.Text.Length - 150);
        foreach (char x in w + " ") ch.Ta.Feed(x, out _, out _);
        if (ch.Ta.Callsign != null && ch.Wpm <= MaxSpotWpm) _dxCall = ch.Ta.Callsign;
    }

    private static bool InAny(List<(double lo, double hi)> segs, double f)
    {
        foreach (var (a, b) in segs) if (f >= a && f <= b) return true;
        return false;
    }

    /// <summary>Band plan check. Outside every listed segment (e.g. a band not in the lists) no limit is applied.</summary>
    private bool Allowed(SigMode m, double f, double lo, double hi)
    {
        if (!UseBandLimits) return true;
        var cw = CwSegments; var ry = RttySegments;
        bool windowCovered = false;
        foreach (var (a, b) in cw) if (b >= lo - 50000 && a <= hi + 50000) windowCovered = true;
        foreach (var (a, b) in ry) if (b >= lo - 50000 && a <= hi + 50000) windowCovered = true;
        if (!windowCovered) return true;
        return InAny(m == SigMode.Cw ? cw : ry, f);
    }

    private void UpdateChannels(List<(double f, double snr)> peaks, double thr, double thrKeep, double lo, double hi)
    {
        double t = _time;
        var mode = Mode;
        const double tol = 20;
        var used = new bool[peaks.Count];

        int Closest(double f, double tolerance)
        {
            int best = -1; double bd = tolerance;
            for (int i = 0; i < peaks.Count; i++)
            {
                double d = Math.Abs(peaks[i].f - f);
                if (d <= bd) { bd = d; best = i; }
            }
            return best;
        }

        // update existing
        foreach (var ch in _channels.OrderByDescending(c => c.Created < t - 1 ? 1 : 0).ThenBy(c => c.Created))
        {
            int i = Closest(ch.FreqHz, tol);
            if (i >= 0 && used[i]) i = -1;
            if (i >= 0)
            {
                used[i] = true;
                ch.LastPeak = t;
                ch.SnrDb = peaks[i].snr;
                ch.FreqHz += 0.1 * (peaks[i].f - ch.FreqHz);
                if (ch.Mode == SigMode.Rtty)
                {
                    int j = Closest(ch.SpaceHz, tol);
                    if (j >= 0) { used[j] = true; ch.SpaceHz += 0.1 * (peaks[j].f - ch.SpaceHz); }
                }
            }
        }

        _blacklist.RemoveAll(b => b.until < t);

        // CW channels that have a twin tone 170 Hz away are RTTY, not CW
        foreach (var ch in _channels)
        {
            if (ch.Mode != SigMode.Cw) continue;
            bool pair = peaks.Any(p => Math.Abs(Math.Abs(p.f - ch.FreqHz) - 170) < 15 && Math.Abs(p.snr - ch.SnrDb) < 8);
            ch.FskScore = Math.Clamp(ch.FskScore + (pair ? 1 : -1), 0, 20);
        }

        // merge duplicates (two channels drifting onto the same signal): keep the older one
        var sorted = _channels.OrderBy(c => c.Created).ToList();
        for (int a = 0; a < sorted.Count; a++)
            for (int b = a + 1; b < sorted.Count; b++)
                if (sorted[a].Mode == sorted[b].Mode && Math.Abs(sorted[a].FreqHz - sorted[b].FreqHz) < 12)
                    _channels.Remove(sorted[b]);

        MarkDuplicateCalls();
        foreach (var d in _channels.Where(c => c.Duplicate && c.Callsign != null))
        {
            var twin = _channels.FirstOrDefault(c => !c.Duplicate && c.Callsign != null && TextAnalyzer.Related(c.Callsign, d.Callsign!));
            _dupBlock.Add((d.FreqHz, t + 120, twin?.Callsign ?? d.Callsign!));
        }
        // a blocked frequency stays blocked only while its stronger twin is still on the air
        _dupBlock.RemoveAll(b => b.until < t || !_channels.Any(c => !c.Duplicate && c.Callsign == b.call &&
            Math.Abs(c.FreqHz - b.f) <= Math.Max(DuplicateCallHz, 30) + 30));

        // remove stale / out of window / wrong mode
        _channels.RemoveAll(ch =>
        {
            if (ch.Duplicate) { Dropped(ch, "doppione di un canale più forte con lo stesso nominativo"); return true; }
            // out of the decode range (zoom in): kept for a while, so zooming back out finds it with its call
            bool outside = ch.FreqHz < lo - 5 || ch.FreqHz > hi + 5;
            if (outside && !ch.Outside) ch.OutSince = t;
            ch.Outside = outside;
            if (outside && t - ch.OutSince > Math.Max(LingerSec, 30)) { Dropped(ch, "fuori dalla vista / finestra di decodifica"); return true; }
            if (outside) { ch.LastPeak = Math.Max(ch.LastPeak, t - 1); return false; }
            double keep = ch.Callsign != null ? Math.Max(LingerSec, CallLingerSec) : LingerSec;
            if (t - ch.LastPeak > keep) { Dropped(ch, $"nessun segnale per {keep:0} s"); return true; }
            if (mode == DecodeMode.Cw && ch.Mode == SigMode.Rtty) return true;
            if (mode == DecodeMode.Rtty && ch.Mode == SigMode.Cw) return true;
            if (!Allowed(ch.Mode, ch.FreqHz, lo, hi)) { Dropped(ch, "fuori dal band plan"); return true; }
            if (mode == DecodeMode.Both && ch.Mode == SigMode.Rtty && !ch.RttyConfirmed && t - ch.Created > 8)
            {
                _blacklist.Add(((ch.FreqHz + ch.SpaceHz) / 2, t + 60));
                return true;
            }
            return false;
        });

        // confirmed RTTY in Both mode wins over CW channels on its tones
        if (mode == DecodeMode.Both)
        {
            foreach (var r in _channels.Where(c => c.Mode == SigMode.Rtty && c.RttyConfirmed).ToList())
                _channels.RemoveAll(c => c.Mode == SigMode.Cw &&
                    (Math.Abs(c.FreqHz - r.FreqHz) < 25 || Math.Abs(c.FreqHz - r.SpaceHz) < 25));
        }

        // keying sidebands / filter skirts of strong signals are not separate stations
        var sideband = new bool[peaks.Count];
        for (int i = 0; i < peaks.Count; i++)
            for (int j = 0; j < peaks.Count; j++)
                if (i != j && Math.Abs(peaks[i].f - peaks[j].f) < 90 && peaks[j].snr - peaks[i].snr > 12)
                { sideband[i] = true; break; }
        _channels.RemoveAll(c => c.Mode == SigMode.Cw && t - c.Created < 3 &&
            peaks.Any(p => Math.Abs(p.f - c.FreqHz) > 20 && Math.Abs(p.f - c.FreqHz) < 90 && p.snr - c.SnrDb > 12));

        // RTTY: pairs of tones 170 Hz apart (looked for among all peaks)
        if (mode != DecodeMode.Cw)
        {
            for (int i = 0; i < peaks.Count; i++)
            {
                if (peaks[i].snr < thr || sideband[i]) continue;
                for (int j = 0; j < peaks.Count; j++)
                {
                    if (j == i || sideband[j] || peaks[j].f >= peaks[i].f) continue;
                    double d = peaks[i].f - peaks[j].f;
                    if (d < 155 || d > 185 || peaks[j].snr < thrKeep || Math.Abs(peaks[j].snr - peaks[i].snr) > 12) continue;
                    double upper = peaks[i].f, lower = peaks[j].f;
                    double mark = RttyReverse ? lower : upper, space = RttyReverse ? upper : lower;
                    bool black = _blacklist.Any(b => Math.Abs(b.f - (mark + space) / 2) < 30);
                    bool exists = _channels.Any(c => c.Mode == SigMode.Rtty &&
                        (Math.Abs(c.FreqHz - mark) < 30 || Math.Abs(c.SpaceHz - space) < 30));
                    bool plan = Allowed(SigMode.Rtty, mark, lo, hi) && Allowed(SigMode.Rtty, space, lo, hi);
                    if (!black && !exists && plan && _channels.Count(c => !c.Outside) < MaxChannels)
                        _channels.Add(NewRtty(mark, space, Math.Max(peaks[i].snr, peaks[j].snr), t));
                    if (mode == DecodeMode.Rtty) { used[i] = used[j] = true; }
                }
            }
        }

        // CW: remaining peaks, strongest first
        if (mode != DecodeMode.Rtty)
        {
            var order = Enumerable.Range(0, peaks.Count).Where(i => !used[i] && !sideband[i] && peaks[i].snr >= thr)
                .OrderByDescending(i => peaks[i].snr).ToList();
            bool full = false;
            foreach (int i in order)
            {
                double f = peaks[i].f;
                bool nearRtty = _channels.Any(c => c.Mode == SigMode.Rtty && c.RttyConfirmed &&
                    (Math.Abs(c.FreqHz - f) < 25 || Math.Abs(c.SpaceHz - f) < 25));
                bool nearCw = _channels.Any(c => c.Mode == SigMode.Cw && Math.Abs(c.FreqHz - f) < tol);
                bool dupBlocked = _dupBlock.Any(b => Math.Abs(b.f - f) < 30);
                if (nearRtty || nearCw || dupBlocked || !Allowed(SigMode.Cw, f, lo, hi)) continue;
                if (_channels.Count(c => !c.Outside) >= MaxChannels)
                {
                    // all decoders busy: a clearly stronger new signal takes the place of the weakest channel that
                    // has not produced a callsign (or has been silent for 20 s). Before, a busy band filled every
                    // decoder with weak signals and strong new stations were never decoded.
                    var victim = _channels.Where(c => !c.Outside && c.Mode == SigMode.Cw &&
                                                      (c.Callsign == null || c.LastChar < 0 || t - c.LastChar > 20) &&
                                                      c.SnrDb < peaks[i].snr - 6)
                                          .OrderBy(c => c.SnrDb).FirstOrDefault();
                    // the warning is for real signals left out, not for the crowd at the threshold
                    if (victim == null) { if (peaks[i].snr >= thr + 10) full = true; continue; }
                    _channels.Remove(victim);
                    Dropped(victim, "decoder ceduto a un segnale più forte");
                    Evicted++;
                }
                _channels.Add(NewCw(f, peaks[i].snr, t));
                used[i] = true;
            }
            ChannelsFull = full;
        }
    }

    private SkimChannel NewCw(double f, double snr, double t)
    {
        var ch = new SkimChannel { Id = _nextId++, Mode = SigMode.Cw, FreqHz = f, SnrDb = snr, Created = t, LastPeak = t };
        ch.A = new Channelizer(_fs, Math.Clamp(CwBandwidthHz, 30, 1000) / 2);
        ch.Cw = new CwDecoder(ch.A.OutRate) { MinSnrDb = MinSnrDb };
        SetupAnalyzer(ch);
        if (UseDeepCw && DeepCw.Available && _channels.Count(c => c.Deep != null) < DeepCwMaxChannels)
        {
            // the network reads the text; the classic decoder keeps measuring speed and signal level
            var ds = new DeepCwStream(ch.A.Stage1Rate, DeepCwWindowSec);
            ch.Deep = ds;
            ch.A.Tap = ds.Push;
            _worker ??= new DeepCwWorker(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
        }
        else ch.Cw.CharDecoded += c => OnRawChar(ch, c);
        return ch;
    }

    /// <summary>Seconds of audio the network looks at (more = better with weak signals, slower).</summary>
    public double DeepCwWindowSec { get; set; } = 6;

    /// <summary>Hands the next window to the worker threads and feeds the text they have settled.</summary>
    private void PumpDeep(SkimChannel ch)
    {
        var ds = ch.Deep!;
        var w = _worker;
        if (w != null && !ch.Outside && !ds.Busy && w.Pending < 16)
        {
            var job = ds.TryMakeJob(_time - ch.LastPeak <= 3.0);
            if (job != null) w.Submit(job);
        }
        string? text = ds.Drain();
        if (text == null) return;
        foreach (char c in text) OnRawChar(ch, c);
    }

    private SkimChannel NewRtty(double mark, double space, double snr, double t)
    {
        var ch = new SkimChannel { Id = _nextId++, Mode = SigMode.Rtty, FreqHz = mark, SpaceHz = space, SnrDb = snr, Created = t, LastPeak = t };
        double cut = Math.Clamp(RttyBandwidthHz, 40, 300) / 2;
        ch.A = new Channelizer(_fs, cut);
        ch.B = new Channelizer(_fs, cut);
        ch.Rtty = new RttyDecoder(ch.A.OutRate);
        SetupAnalyzer(ch);
        ch.Rtty.CharDecoded += c => OnRawChar(ch, c);
        return ch;
    }

    /// <summary>5NN is highlighted only with split on and only inside the split decoding window.</summary>
    private bool FiveNnAllowed(double f)
    {
        if (!Split) return false;
        var (lo, hi) = GetDecodeRange();
        return f >= lo && f <= hi;
    }

    /// <summary>Same callsign on two channels closer than DuplicateCallHz: the weaker one is marked for removal.</summary>
    private void MarkDuplicateCalls()
    {
        if (DuplicateCallHz <= 0) return;
        for (int a = 0; a < _channels.Count; a++)
        {
            var x = _channels[a];
            if (x.Duplicate || x.Callsign == null || x.Outside) continue;
            for (int b = a + 1; b < _channels.Count; b++)
            {
                var y = _channels[b];
                if (y.Duplicate || y.Outside || y.Callsign == null || !TextAnalyzer.Related(y.Callsign, x.Callsign) || Math.Abs(x.FreqHz - y.FreqHz) > DuplicateCallHz) continue;
                // a partial copy goes, whatever its strength; otherwise the weaker one goes
                if (TextAnalyzer.IsFragment(x.Callsign, y.Callsign)) { x.Duplicate = true; break; }
                if (TextAnalyzer.IsFragment(y.Callsign, x.Callsign)) { y.Duplicate = true; continue; }
                // the established channel wins unless the newcomer is clearly stronger: a strong signal has weak
                // copies 20 Hz away whose level flickers above the real one now and then
                double bx = x.SnrDb + (x.Created < y.Created - 10 ? 6 : 0), by = y.SnrDb + (y.Created < x.Created - 10 ? 6 : 0);
                if (by > bx) { x.Duplicate = true; break; }
                y.Duplicate = true;
            }
        }
    }

    /// <summary>Same call, or a copy differing by one character (busted decode of the same station).</summary>
    internal static bool SimilarCalls(string a, string b)
    {
        if (a == b) return true;
        if (Math.Abs(a.Length - b.Length) > 1 || Math.Min(a.Length, b.Length) < 4) return false;
        int i = 0, j = 0, diff = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++diff > 1) return false;
            if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }
        diff += (a.Length - i) + (b.Length - j);
        return diff <= 1;
    }

    private bool HasStrongerTwin(SkimChannel ch)
    {
        if (DuplicateCallHz <= 0 || ch.Callsign == null) return false;
        foreach (var o in _channels)
            if (o != ch && !o.Duplicate && o.Callsign != null && TextAnalyzer.Related(o.Callsign, ch.Callsign) &&
                Math.Abs(o.FreqHz - ch.FreqHz) <= DuplicateCallHz &&
                (TextAnalyzer.IsFragment(ch.Callsign, o.Callsign) ||
                 (o.SnrDb + (o.Created < ch.Created - 10 ? 6 : 0) >= ch.SnrDb + (ch.Created < o.Created - 10 ? 6 : 0) && !TextAnalyzer.IsFragment(o.Callsign, ch.Callsign))))
                return true;
        return false;
    }

    /// <summary>Country filter: a call outside the approved countries, or no call at all unless allowed, is hidden.</summary>
    private bool Allowed(SkimChannel c)
    {
        var f = CallAllowed;
        if (f == null) return true;
        return c.Callsign == null ? ShowUnknownWhenFiltered : f(c.Callsign);
    }

    private void SetupAnalyzer(SkimChannel ch)
    {
        ch.Ta.RepeatsRequired = CallRepeats;
        ch.Ta.IsKnown = w => IsKnownCall?.Invoke(w) ?? false;
        ch.Ta.OnlyKnownNow = () => OnlyKnownCalls && IsKnownCall != null;
        ch.Ta.IsValidPrefix = w => IsValidPrefix?.Invoke(w) ?? true;
    }

    // ---- ghost filter: characters are collected into words, implausible words are dropped ----
    private void OnRawChar(SkimChannel ch, char c)
    {
        if (GhostFilter <= 0) { OnChar(ch, c); return; }
        if (c == ' ') { FlushWord(ch); return; }
        ch.Word.Append(c);
        ch.WordLastT = _time;
        if (ch.Word.Length >= 14) FlushWord(ch);
    }

    internal static bool PlausibleWord(string w)
    {
        if (w.Length == 0) return false;
        if (w == "TEST" || w == "HI" || w == "K" || w == "R" || w == "?" || w == "5" ) return true;
        if (w.Length == 1) return false;                       // isolated E, T, I, N ...
        bool onlyDits = true;
        foreach (char c in w) if ("EISHT5".IndexOf(c) < 0) { onlyDits = false; break; }
        if (onlyDits) return false;                            // EEIE, TTE, ISE ...
        int et = 0;
        foreach (char c in w) if (c == 'E' || c == 'T') et++;
        if (w.Length >= 4 && et * 10 >= w.Length * 7) return false;   // mostly E/T
        return true;
    }

    private void FlushWord(SkimChannel ch)
    {
        if (ch.Word.Length == 0) return;
        string w = ch.Word.ToString();
        ch.Word.Clear();
        if (!PlausibleWord(w)) return;
        foreach (char c in w) OnChar(ch, c);
        OnChar(ch, ' ');
    }

    private void OnChar(SkimChannel ch, char c)
    {
        if (c == ' ' && (ch.Text.Length == 0 || ch.Text[^1] == ' ')) return;
        ch.Text.Append(c);
        if (ch.Text.Length > 400) ch.Text.Remove(0, ch.Text.Length - 300);
        ch.LastChar = _time;
        ch.Ta.Feed(c, out bool five, out bool call);
        bool reportable = ch.Mode == SigMode.Cw ? !ch.FskSuspect : (ch.RttyConfirmed || Mode == DecodeMode.Rtty);
        if (!reportable || ch.Duplicate) return;
        if (!Allowed(ch)) return;                   // country filter: no highlight, no spot
        if (ch.TooFast(MaxSpotWpm, _time)) return;   // speed above the limit for a while: noise, not a station
        if (call && HasStrongerTwin(ch)) { ch.Duplicate = true; return; }   // weaker copy: no spot, removed next cycle
        if (five && FiveNnAllowed(ch.FreqHz))
        {
            ch.FiveNnAt = _time;
            FiveNnFound?.Invoke(ch);
        }
        if (call) CallsignFound?.Invoke(ch);
    }
}
