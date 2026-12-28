using System;
using System.Collections.Generic;

namespace SunSkim.Dsp;

/// <summary>
/// The last three 5NN heard: where (frequency) and when. Rank 0 is the newest (red), 1 the one before (yellow),
/// 2 the oldest (green). Also tells on which side of the TX frequency (VFO B) the DX is answering: the trend.
/// </summary>
public sealed class FiveNnTrail
{
    public const int Max = 3;
    private readonly List<(double F, double T)> _l = new();   // oldest first
    /// <summary>Seconds after which a marker goes away.</summary>
    public double LifeSec { get; set; } = 300;

    /// <summary>A 5NN within 60 Hz of an earlier marker moves that marker (the station is the same).</summary>
    public void Add(double freqHz, double nowSec)
    {
        _l.RemoveAll(x => Math.Abs(x.F - freqHz) < 60);
        _l.Add((freqHz, nowSec));
        while (_l.Count > Max) _l.RemoveAt(0);
    }

    public void Prune(double nowSec) => _l.RemoveAll(x => nowSec - x.T > LifeSec);
    public void Clear() => _l.Clear();
    public int Count => _l.Count;

    /// <summary>Markers with their rank (0 = newest).</summary>
    public List<(double F, int Rank)> Items()
    {
        var r = new List<(double, int)>(_l.Count);
        for (int i = 0; i < _l.Count; i++) r.Add((_l[_l.Count - 1 - i].F, i));
        return r;
    }

    /// <summary>-1 = the DX answers below the reference frequency, +1 = above, 0 = no clear trend.
    /// The two newest 5NN decide when they are on the same side; else the newest one does.</summary>
    public int Trend(double refHz, double deadHz = 30)
    {
        if (_l.Count == 0) return 0;
        int Side(double f) => f - refHz > deadHz ? 1 : f - refHz < -deadHz ? -1 : 0;
        int s0 = Side(_l[^1].F);
        if (_l.Count >= 2)
        {
            int s1 = Side(_l[^2].F);
            if (s0 == 0) return s1;
            if (s1 == s0) return s0;
        }
        return s0;
    }
}
