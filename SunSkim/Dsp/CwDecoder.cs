using System;
using System.Collections.Generic;

namespace SunSkim.Dsp;

/// <summary>Adaptive CW decoder working on an envelope stream (~500 samples/s).</summary>
public sealed class CwDecoder
{
    private static readonly Dictionary<string, char> Morse = new()
    {
        [".-"] = 'A', ["-..."] = 'B', ["-.-."] = 'C', ["-.."] = 'D', ["."] = 'E', ["..-."] = 'F',
        ["--."] = 'G', ["...."] = 'H', [".."] = 'I', [".---"] = 'J', ["-.-"] = 'K', [".-.."] = 'L',
        ["--"] = 'M', ["-."] = 'N', ["---"] = 'O', [".--."] = 'P', ["--.-"] = 'Q', [".-."] = 'R',
        ["..."] = 'S', ["-"] = 'T', ["..-"] = 'U', ["...-"] = 'V', [".--"] = 'W', ["-..-"] = 'X',
        ["-.--"] = 'Y', ["--.."] = 'Z',
        ["-----"] = '0', [".----"] = '1', ["..---"] = '2', ["...--"] = '3', ["....-"] = '4',
        ["....."] = '5', ["-...."] = '6', ["--..."] = '7', ["---.."] = '8', ["----."] = '9',
        ["-..-."] = '/', ["..--.."] = '?', ["-...-"] = '=', [".-.-.-"] = '.', ["--..--"] = ',',
        [".-.-."] = '+', ["-....-"] = '-', ["...-.-"] = '!', // ! = <SK>
    };

    private readonly double _rate;
    private readonly int _deb;
    private double _sig, _noise;
    private bool _init, _key;
    private int _run, _pend;
    private string _code = "";
    private bool _spaceNeeded;
    private double _dit;
    private readonly double[] _marks = new double[16];
    private int _markCount, _markIdx;

    public event Action<char>? CharDecoded;

    public CwDecoder(double rate, double initialWpm = 25)
    {
        _rate = rate;
        _deb = Math.Max(2, (int)Math.Round(0.005 * rate));
        _dit = 1.2 / initialWpm * rate;
    }

    /// <summary>Minimum SNR (dB, envelope) a character must have to be emitted.</summary>
    public double MinSnrDb { get => _minSnrDb; set { _minSnrDb = value; _minRatio = Math.Pow(10, value / 20.0); } }
    private double _minSnrDb = 11, _minRatio = Math.Pow(10, 11 / 20.0);
    private double _markPeak, _charMinPeak = double.MaxValue;

    public double Wpm => 1.2 * _rate / _dit;
    public double SnrDb => _noise > 0 ? 20 * Math.Log10(Math.Max(_sig, _noise) / _noise) : 0;
    public bool Active => _sig > _minRatio * _noise;
    public bool KeyDown => _key;

    private readonly float[] _ma = new float[4];
    private int _maIdx;

    public void Process(float eIn)
    {
        // short moving average (~8 ms) to tame noise spikes
        _ma[_maIdx] = eIn; _maIdx = (_maIdx + 1) & 3;
        float e = 0.25f * (_ma[0] + _ma[1] + _ma[2] + _ma[3]);
        if (!_init) { _noise = e + 1e-20; _sig = _noise; _init = true; }
        double thrHi = Math.Max(_noise + 0.55 * (_sig - _noise), _noise * 2.4);
        double thrLo = Math.Max(_noise + 0.40 * (_sig - _noise), _noise * 1.8);
        bool raw = _key ? e > thrLo : e > thrHi;
        _run++;
        if (raw != _key)
        {
            if (++_pend >= _deb)
            {
                int dur = _run - _pend;
                bool was = _key;
                _key = raw; _run = _pend; _pend = 0;
                if (was) MarkEnd(dur);
                else _markPeak = 0;
            }
        }
        else _pend = 0;

        if (_key)
        {
            _sig += (e > _sig ? 0.2 : 0.02) * (e - _sig);
            if (e > _markPeak) _markPeak = e;
        }
        else
        {
            _noise += (e < _noise ? 0.02 : 0.01) * (e - _noise);
            if (_noise < 1e-20) _noise = 1e-20;
            _sig = Math.Max(_noise, _sig - (_sig - _noise) * 0.0015);
            SpaceTimeouts();
        }
    }

    private void SpaceTimeouts()
    {
        if (_code.Length > 0 && _run >= 2.0 * _dit) EmitCode();
        if (_spaceNeeded && _run >= 5.0 * _dit)
        {
            _spaceNeeded = false;
            if (Active) CharDecoded?.Invoke(' ');
        }
    }

    private void EmitCode()
    {
        string c = _code; _code = "";
        double minPeak = _charMinPeak; _charMinPeak = double.MaxValue;
        if (!Active) return;
        if (minPeak < _minRatio * _noise) return;   // weak element: probably noise
        if (Morse.TryGetValue(c, out char ch))
        {
            CharDecoded?.Invoke(ch);
            _spaceNeeded = true;
        }
    }

    private void MarkEnd(int dur)
    {
        if (dur > 10 * _dit && dur > _rate * 0.3) { _code = ""; return; } // carrier / tuning
        if (_markPeak >= _minRatio * _noise) AddMark(dur);   // only clean marks train the speed estimate
        _charMinPeak = Math.Min(_charMinPeak, _markPeak);
        _code += dur > 2.0 * _dit ? '-' : '.';
        if (_code.Length > 7) _code = "";
    }

    private void AddMark(double d)
    {
        _marks[_markIdx] = d; _markIdx = (_markIdx + 1) % _marks.Length;
        if (_markCount < _marks.Length) _markCount++;
        if (_markCount < 3) return;
        double mn = double.MaxValue, mx = 0, sum = 0;
        for (int i = 0; i < _markCount; i++) { mn = Math.Min(mn, _marks[i]); mx = Math.Max(mx, _marks[i]); sum += _marks[i]; }
        if (mx >= 2.0 * mn)
        {
            double t = Math.Sqrt(mn * mx), lo = mn, hi = mx;
            for (int it = 0; it < 6; it++)
            {
                double sl = 0, sh = 0; int nl = 0, nh = 0;
                for (int i = 0; i < _markCount; i++)
                {
                    if (_marks[i] < t) { sl += _marks[i]; nl++; } else { sh += _marks[i]; nh++; }
                }
                if (nl == 0 || nh == 0) break;
                lo = sl / nl; hi = sh / nh;
                t = Math.Sqrt(lo * hi);
            }
            double ratio = hi / lo;
            if (ratio > 1.8 && ratio < 6)
            {
                double est = (lo + hi / 3.0) / 2.0;
                _dit = 0.5 * _dit + 0.5 * est;
            }
        }
        else
        {
            double avg = sum / _markCount;
            double est = avg < 2.0 * _dit ? avg : avg / 3.0;
            _dit = 0.85 * _dit + 0.15 * est;
        }
        _dit = Math.Clamp(_dit, _rate * 0.012, _rate * 0.2);
    }
}
