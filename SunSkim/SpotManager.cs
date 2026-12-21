using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>Sends decoded stations as TCI spots to the SunSDR2 panorama and removes them when they expire.</summary>
public sealed class SpotManager
{
    private readonly TciClient _tci;
    private readonly Func<AppSettings> _settings;
    private readonly Dictionary<string, (double freq, DateTime sent, bool five)> _sent = new();
    private readonly object _lock = new();

    public SpotManager(TciClient tci, Func<AppSettings> settings)
    {
        _tci = tci; _settings = settings;
    }

    public void Spot(string label, double freqHz, SigMode mode, bool fiveNn, double snrDb, double wpm)
    {
        var s = _settings();
        if (!s.SendSpots || !_tci.IsConnected) return;
        if (fiveNn && !s.Spot5nn) fiveNn = false;
        label = Sanitize(label);
        if (label.Length == 0) return;
        var now = DateTime.UtcNow;
        bool dropAnon = false;
        lock (_lock)
        {
            if (_sent.TryGetValue(label, out var old) && Math.Abs(old.freq - freqHz) < 40 &&
                ((old.five == fiveNn && (now - old.sent).TotalSeconds < (fiveNn ? 30 : 90)) || (old.five && !fiveNn && (now - old.sent).TotalSeconds < 60)))
                return;
            _sent[label] = (freqHz, now, fiveNn);
            // a generic "5NN" marker is replaced by the real callsign once it is known
            if (label != "5NN" && _sent.TryGetValue("5NN", out var anon) && Math.Abs(anon.freq - freqHz) < 50)
            {
                _sent.Remove("5NN");
                dropAnon = true;
            }
        }
        if (dropAnon) _tci.Send("spot_delete:5NN;");
        int argb = fiveNn ? s.Color5nn : mode == SigMode.Cw ? s.ColorCw : s.ColorRtty;
        string m = mode == SigMode.Cw ? "cw" : "rtty";
        string text = fiveNn
            ? "5NN SunSkim"
            : mode == SigMode.Cw
                ? string.Format(CultureInfo.InvariantCulture, "SunSkim {0:0} dB {1:0} wpm", snrDb, wpm)
                : string.Format(CultureInfo.InvariantCulture, "SunSkim {0:0} dB", snrDb);
        _tci.Send(string.Format(CultureInfo.InvariantCulture, "spot:{0},{1},{2},{3},{4};",
            label, m, (long)Math.Round(freqHz), unchecked((uint)argb), text));
    }

    /// <summary>Delete spots older than the configured lifetime.</summary>
    public void Expire()
    {
        var life = TimeSpan.FromMinutes(Math.Max(1, _settings().SpotLifetimeMin));
        List<string> old;
        lock (_lock)
        {
            old = _sent.Where(kv => DateTime.UtcNow - kv.Value.sent > life).Select(kv => kv.Key).ToList();
            foreach (var k in old) _sent.Remove(k);
        }
        foreach (var k in old) _tci.Send($"spot_delete:{k};");
    }

    /// <summary>Delete every spot created by SunSkim (other spots on the panorama are left alone).</summary>
    public void DeleteAll()
    {
        List<string> all;
        lock (_lock) { all = _sent.Keys.ToList(); _sent.Clear(); }
        foreach (var k in all) _tci.Send($"spot_delete:{k};");
    }

    public void Forget() { lock (_lock) _sent.Clear(); }

    private static string Sanitize(string s)
    {
        var chars = s.ToUpperInvariant().Where(c => char.IsLetterOrDigit(c) || c == '/').ToArray();
        return new string(chars);
    }
}
