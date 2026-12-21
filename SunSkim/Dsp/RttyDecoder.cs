using System;

namespace SunSkim.Dsp;

/// <summary>45.45 baud Baudot RTTY decoder working on mark/space envelopes (~500 samples/s).</summary>
public sealed class RttyDecoder
{
    private const string Ltrs = "\0E\nA SIU\rDRJNFCKTZLWHYPQOBG\u000fMXV\u000e";
    private const string Figs = "\03\n- \a87\r$4',!:(5\")2#6019?&\u000f./;\u000e";

    private readonly double _spb;
    private double _mPk, _sPk, _mFl, _sFl;
    private bool _init;
    private bool _inChar, _lastBit = true;
    private double _t;
    private readonly double[] _acc = new double[7];
    private bool _figs;
    // correlation stats
    private double _em, _es, _emm, _ess, _ems;
    private long _samples;
    private int _good, _bad;

    public event Action<char>? CharDecoded;
    /// <summary>Characters are emitted only when mark/space are clearly anti-correlated (real FSK).</summary>
    public double MaxCorrelation { get; set; } = -0.3;

    public RttyDecoder(double rate, double baud = 45.45)
    {
        _spb = rate / baud;
    }

    /// <summary>Correlation between normalised mark and space envelopes (RTTY is strongly negative).</summary>
    public double Correlation
    {
        get
        {
            double vm = _emm - _em * _em, vs = _ess - _es * _es;
            if (vm <= 1e-9 || vs <= 1e-9) return 0;
            return (_ems - _em * _es) / Math.Sqrt(vm * vs);
        }
    }
    public double SecondsOfData => _samples / (_spb * 45.45);
    public double GoodRatio => _good + _bad == 0 ? 0 : (double)_good / (_good + _bad);

    public void Process(float m, float s)
    {
        _samples++;
        if (!_init) { _mPk = _mFl = m; _sPk = _sFl = s; _init = true; }
        Track(ref _mPk, ref _mFl, m);
        Track(ref _sPk, ref _sFl, s);
        double mn = (m - _mFl) / Math.Max(1e-20, _mPk - _mFl);
        double sn = (s - _sFl) / Math.Max(1e-20, _sPk - _sFl);
        mn = Math.Clamp(mn, -0.5, 1.5); sn = Math.Clamp(sn, -0.5, 1.5);

        const double a = 0.003;
        _em += a * (mn - _em); _es += a * (sn - _es);
        _emm += a * (mn * mn - _emm); _ess += a * (sn * sn - _ess); _ems += a * (mn * sn - _ems);

        double d = mn - sn;
        bool bit = d > 0;
        if (!_inChar)
        {
            if (_lastBit && !bit)
            {
                _inChar = true; _t = 0;
                Array.Clear(_acc);
            }
        }
        else
        {
            _t += 1;
            double pos = _t / _spb;
            int idx = (int)pos;
            double frac = pos - idx;
            if (idx < 7 && frac > 0.2 && frac < 0.8) _acc[idx] += d;
            if (idx == 0 && frac >= 0.8 && _acc[0] >= 0) { _inChar = false; } // false start
            else if (pos >= 6.8)
            {
                _inChar = false;
                if (_acc[0] < 0 && _acc[6] > 0)
                {
                    int code = 0;
                    for (int b = 0; b < 5; b++) if (_acc[b + 1] > 0) code |= 1 << b;
                    _good++;
                    Emit(code);
                }
                else _bad++;
                if (_good + _bad > 200) { _good /= 2; _bad /= 2; }
            }
        }
        _lastBit = bit;
    }

    private static void Track(ref double pk, ref double fl, double v)
    {
        if (v > pk) pk += 0.15 * (v - pk); else pk += 0.0015 * (v - pk);
        if (v < fl) fl += 0.15 * (v - fl); else fl += 0.0015 * (v - fl);
        if (pk < fl) pk = fl;
    }

    private void Emit(int code)
    {
        if (code == 0x1f) { _figs = false; return; }
        if (code == 0x1b) { _figs = true; return; }
        char c = (_figs ? Figs : Ltrs)[code];
        if (Correlation > MaxCorrelation) return;   // not FSK-like: noise
        if (c == ' ') _figs = false; // unshift on space
        if (c == '\r' || c == '\n') c = ' ';
        if (c < ' ') return;
        CharDecoded?.Invoke(c);
    }
}
