using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>
/// Sends decoded stations as TCI spots to the SunSDR2 panorama and as DX-cluster lines to the telnet server,
/// removes them when they expire and manages the two split-window markers.
/// </summary>
public sealed class SpotManager
{
    private readonly TciClient _tci;
    private readonly Func<AppSettings> _settings;
    private readonly TelnetServer? _telnet;
    private readonly Dictionary<string, (double freq, DateTime sent, bool five)> _sent = new();
    private readonly object _lock = new();

    // split window markers
    private bool _markersShown;
    private double _mLo, _mHi;
    private string _mStart = "", _mEnd = "";
    private DateTime _mLast = DateTime.MinValue;

    public SpotManager(TciClient tci, Func<AppSettings> settings, TelnetServer? telnet = null)
    {
        _tci = tci; _settings = settings; _telnet = telnet;
    }

    public bool MarkersShown => _markersShown;

    public void Spot(string label, double freqHz, SigMode mode, bool fiveNn, double snrDb, double wpm, bool cq = false)
    {
        var s = _settings();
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

        if (s.SendSpots && _tci.IsConnected)
        {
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

        if (_telnet != null && s.TelnetEnabled && label != "5NN")
        {
            string comment = mode == SigMode.Cw
                ? string.Format(CultureInfo.InvariantCulture, "CW {0,3:0} dB {1,3:0} WPM {2}", snrDb, wpm, fiveNn ? "5NN" : cq ? "CQ" : "")
                : string.Format(CultureInfo.InvariantCulture, "RTTY {0,3:0} dB 45 BPS {1}", snrDb, fiveNn ? "599" : cq ? "CQ" : "");
            string spotter = string.IsNullOrWhiteSpace(s.TelnetSpotter) ? "SUNSKIM-#" : s.TelnetSpotter.Trim().ToUpperInvariant();
            _telnet.Broadcast(TelnetServer.FormatSpot(spotter, freqHz, label, comment.TrimEnd(), now));
        }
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

    /// <summary>Delete every spot created by SunSkim, markers included (other spots are left alone).</summary>
    public void DeleteAll()
    {
        List<string> all;
        lock (_lock) { all = _sent.Keys.ToList(); _sent.Clear(); }
        foreach (var k in all) _tci.Send($"spot_delete:{k};");
        UpdateMarkers(false, 0, 0);
    }

    /// <summary>Connection lost: the radio no longer has our spots.</summary>
    public void Forget()
    {
        lock (_lock) _sent.Clear();
        _markersShown = false;
    }

    /// <summary>
    /// Shows two markers on the SunSDR2 panorama at the start and end of the decoding window while split is active,
    /// and deletes them when split is turned off.
    /// </summary>
    public void UpdateMarkers(bool splitActive, double lo, double hi)
    {
        var s = _settings();
        bool want = splitActive && s.ShowSplitMarkers && _tci.IsConnected && hi > lo && lo > 0;
        string start = MarkerLabel(s.MarkerStart, "["), end = MarkerLabel(s.MarkerEnd, "]");
        if (!want)
        {
            if (_markersShown)
            {
                _tci.Send($"spot_delete:{_mStart};");
                _tci.Send($"spot_delete:{_mEnd};");
                _markersShown = false;
            }
            return;
        }
        if (_markersShown && Math.Abs(lo - _mLo) < 5 && Math.Abs(hi - _mHi) < 5 && start == _mStart && end == _mEnd) return;
        if (_markersShown && (DateTime.UtcNow - _mLast).TotalMilliseconds < 250) return;
        if (_markersShown)
        {
            _tci.Send($"spot_delete:{_mStart};");
            _tci.Send($"spot_delete:{_mEnd};");
        }
        uint color = unchecked((uint)s.ColorMarker);
        _tci.Send(string.Format(CultureInfo.InvariantCulture, "spot:{0},cw,{1},{2},Inizio finestra SunSkim;", start, (long)Math.Round(lo), color));
        _tci.Send(string.Format(CultureInfo.InvariantCulture, "spot:{0},cw,{1},{2},Fine finestra SunSkim;", end, (long)Math.Round(hi), color));
        _markersShown = true;
        _mLo = lo; _mHi = hi; _mStart = start; _mEnd = end; _mLast = DateTime.UtcNow;
    }

    private static string MarkerLabel(string? s, string def)
    {
        var t = new string((s ?? "").Where(c => c != ',' && c != ';' && c != ':' && !char.IsWhiteSpace(c)).ToArray());
        return t.Length == 0 ? def : t;
    }

    private static string Sanitize(string s)
    {
        var chars = s.ToUpperInvariant().Where(c => char.IsLetterOrDigit(c) || c == '/').ToArray();
        return new string(chars);
    }
}
