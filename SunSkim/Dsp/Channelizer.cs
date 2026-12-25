using System;

namespace SunSkim.Dsp;

public static class FirDesign
{
    /// <summary>Blackman windowed-sinc low pass, unity DC gain. cutoffHz is the -6 dB point.</summary>
    public static float[] LowPass(int n, double cutoffHz, double fs)
    {
        if ((n & 1) == 0) n++;
        var h = new float[n];
        double fc = cutoffHz / fs;
        int m = n - 1;
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            double x = i - m / 2.0;
            double s = x == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
            double w = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / m) + 0.08 * Math.Cos(4 * Math.PI * i / m);
            h[i] = (float)(s * w);
            sum += h[i];
        }
        for (int i = 0; i < n; i++) h[i] = (float)(h[i] / sum);
        return h;
    }

    public static int Odd(int n) => (n & 1) == 0 ? n + 1 : n;
}

/// <summary>Complex FIR decimator (computes outputs only every D inputs).</summary>
public sealed class ComplexDecimator
{
    private readonly float[] _h;
    private readonly int _n, _d;
    private readonly float[] _br, _bi;
    private int _pos, _cnt;

    public ComplexDecimator(float[] taps, int decim)
    {
        _h = taps; _n = taps.Length; _d = Math.Max(1, decim);
        _br = new float[2 * _n]; _bi = new float[2 * _n];
    }

    public bool Push(float re, float im, out float oRe, out float oIm)
    {
        _pos--; if (_pos < 0) _pos = _n - 1;
        _br[_pos] = re; _br[_pos + _n] = re;
        _bi[_pos] = im; _bi[_pos + _n] = im;
        if (++_cnt < _d) { oRe = oIm = 0; return false; }
        _cnt = 0;
        float sr = 0, si = 0;
        var h = _h; var br = _br; var bi = _bi; int p = _pos;
        for (int k = 0; k < h.Length; k++)
        {
            float c = h[k];
            sr += c * br[p + k];
            si += c * bi[p + k];
        }
        oRe = sr; oIm = si;
        return true;
    }
}

/// <summary>
/// Narrow-band channel: mixes the IQ stream down by an offset, filters to +/- cutoff and
/// decimates to about 500 samples/s, returning the envelope (magnitude).
/// </summary>
public sealed class Channelizer
{
    private readonly double _fs;
    private readonly ComplexDecimator _s1, _s2;
    public readonly double OutRate;
    public readonly int TotalDecimation;
    /// <summary>Complex samples per second after the first decimation stage (about 3000).</summary>
    public readonly double Stage1Rate;
    /// <summary>Called with every complex sample of the first stage (channel at 0 Hz, about +/-1.5 kHz wide).</summary>
    public Action<float, float>? Tap;
    private double _cr = 1, _ci = 0, _wr = 1, _wi = 0;
    private double _offset = double.NaN;
    private int _renorm;

    public Channelizer(double fs, double cutoffHz, double targetRate = 500)
    {
        _fs = fs;
        int d1 = Math.Max(1, (int)Math.Round(fs / 3000.0));
        double fs1 = fs / d1;
        Stage1Rate = fs1;
        int n1 = FirDesign.Odd((int)Math.Ceiling(5.5 * fs / Math.Max(300, fs1 - 800)));
        _s1 = new ComplexDecimator(FirDesign.LowPass(n1, fs1 / 2, fs), d1);
        int d2 = Math.Max(1, (int)Math.Round(fs1 / targetRate));
        int n2 = FirDesign.Odd((int)Math.Ceiling(5.5 * fs1 / Math.Max(20, cutoffHz)));
        _s2 = new ComplexDecimator(FirDesign.LowPass(n2, cutoffHz, fs1), d2);
        OutRate = fs1 / d2;
        TotalDecimation = d1 * d2;
    }

    public void SetOffset(double hz)
    {
        if (hz == _offset) return;
        _offset = hz;
        double w = -2.0 * Math.PI * hz / _fs;
        _wr = Math.Cos(w); _wi = Math.Sin(w);
    }

    /// <summary>Process nComplex interleaved IQ samples; writes envelope samples into output, returns count.</summary>
    public int Process(float[] iq, int nComplex, float[] output)
    {
        int o = 0;
        double cr = _cr, ci = _ci, wr = _wr, wi = _wi;
        for (int i = 0; i < nComplex; i++)
        {
            float xr = iq[2 * i], xi = iq[2 * i + 1];
            float yr = (float)(xr * cr - xi * ci);
            float yi = (float)(xr * ci + xi * cr);
            double ncr = cr * wr - ci * wi;
            ci = cr * wi + ci * wr; cr = ncr;
            if (++_renorm >= 2048)
            {
                _renorm = 0;
                double mag = Math.Sqrt(cr * cr + ci * ci);
                cr /= mag; ci /= mag;
            }
            if (_s1.Push(yr, yi, out float ar, out float ai))
            {
                Tap?.Invoke(ar, ai);
                if (_s2.Push(ar, ai, out float br, out float bi) && o < output.Length) output[o++] = MathF.Sqrt(br * br + bi * bi);
            }
        }
        _cr = cr; _ci = ci;
        return o;
    }
}
