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
    private readonly Func<IRadioSource?> _radio;
    private readonly Func<AppSettings> _settings;
    private readonly TelnetServer? _telnet;
    private readonly Dictionary<string, (double freq, DateTime sent, bool five, DateTime heard)> _sent = new();
    private readonly object _lock = new();
    /// <summary>Decoder channel that produced each spot: the spot lives while that channel is on the air,
    /// whatever call the channel shows at the moment.</summary>
    private readonly Dictionary<string, int> _chanOf = new();

    // split window markers
    private bool _markersShown;
    private double _mLo, _mHi;
    private string _mStart = "", _mEnd = "";
    private DateTime _mLast = DateTime.MinValue;

    public SpotManager(Func<IRadioSource?> radio, Func<AppSettings> settings, TelnetServer? telnet = null)
    {
        _radio = radio; _settings = settings; _telnet = telnet;
    }

    // ---- last three 5NN (green / yellow / red) and the Trend Bar, drawn as spots on the radio ----
    private readonly Dictionary<int, (string Label, long Hz, int Argb)> _marksSent = new();
    private (string Label, long Hz)? _trendSent;
    private DateTime _trendLast = DateTime.MinValue;
    private static readonly int[] RankColors = { unchecked((int)0xFFFF2020), unchecked((int)0xFFFFE600), unchecked((int)0xFF32CD32) };   // newest red, then yellow, oldest green
    private static string Suffix => AppSettings.Session > 1 ? AppSettings.Session.ToString(CultureInfo.InvariantCulture) : "";

    /// <summary>The label of a 5NN marker: the symbol, made unique by invisible characters (the radio keys spots by label).</summary>
    public static string FiveNnLabel(string? symbol, int rank)
    {
        string sym = new string((symbol ?? "").Where(c => c != ',' && c != ';' && c != ':' && !char.IsWhiteSpace(c)).ToArray());
        if (sym.Length == 0) sym = "\u25BC";
        return sym + new string(' ', rank) + Suffix;      // trailing spaces: the same look, a different label for the radio
    }

    public void UpdateFiveNnMarks(IReadOnlyList<(double F, int Rank)> items)
    {
        var s = _settings();
        var r = _radio();
        var want = new Dictionary<int, (string Label, long Hz, int Argb)>();
        if (s.ShowFiveNnMarks && s.MarksToRadio && Connected && r != null)
            foreach (var (f, rank) in items)
                if (rank >= 0 && rank < RankColors.Length) want[rank] = (FiveNnLabel(s.FiveNnSymbol, rank), (long)Math.Round(f), RankColors[rank]);
        foreach (var kv in _marksSent.ToList())
            if (!want.TryGetValue(kv.Key, out var w) || w != kv.Value) { Del(kv.Value.Label); _marksSent.Remove(kv.Key); }
        foreach (var kv in want)
            if (!_marksSent.ContainsKey(kv.Key))
            {
                r!.SendSpot(kv.Value.Label, kv.Value.Hz, "cw", kv.Value.Argb, "5NN JNR_SKM");
                _marksSent[kv.Key] = kv.Value;
            }
    }

    internal static string Sym(string? v, string def)
    {
        string t = new string((v ?? "").Where(c => c != ',' && c != ';' && c != ':' && !char.IsWhiteSpace(c)).ToArray());
        return t.Length == 0 ? def : t;
    }

    // ---- the 5NN spot on the radio goes away after 30 s, or as soon as a newer 5NN appears ----
    private (string Label, bool Anon, double Freq, SigMode Mode, double Snr, double Wpm, DateTime T)? _last5;

    private void Retire5nn((string Label, bool Anon, double Freq, SigMode Mode, double Snr, double Wpm, DateTime T) p)
    {
        var s = _settings();
        var radio = _radio();
        bool restore = false;
        lock (_lock)
        {
            if (p.Anon) _sent.Remove("5NN");
            else if (_sent.TryGetValue(p.Label, out var v) && v.five) { _sent[p.Label] = (v.freq, v.sent, false, v.heard); restore = true; }
        }
        if (radio == null || !radio.IsConnected) return;
        if (p.Anon) { Del("5NN"); return; }
        if (!restore) return;
        // the station keeps its normal spot: only the 5NN colour and text go
        string m = p.Mode == SigMode.Cw ? "cw" : "rtty";
        string text = p.Mode == SigMode.Cw
            ? string.Format(CultureInfo.InvariantCulture, "JNR_SKM {0:0} dB {1:0} wpm", p.Snr, p.Wpm)
            : string.Format(CultureInfo.InvariantCulture, "JNR_SKM {0:0} dB", p.Snr);
        radio.SendSpot(p.Label, p.Freq, m, p.Mode == SigMode.Cw ? s.ColorCw : s.ColorRtty, text);
    }

    /// <summary>Call often: retires the last 5NN spot when it is older than the set time.</summary>
    public void Expire5nn()
    {
        var p = _last5;
        if (p == null) return;
        if ((DateTime.UtcNow - p.Value.T).TotalSeconds < Math.Clamp(_settings().Spot5nnSec, 5, 600)) return;
        _last5 = null;
        Retire5nn(p.Value);
    }

    /// <summary>Trend Bar: a red arrow beside VFO B on the radio display, pointing to the side where the DX is answering.</summary>
    public void UpdateTrend(int dir, double vfoBHz)
    {
        var s = _settings();
        var r = _radio();
        bool on = s.TrendBar && s.TrendToRadio && Connected && r != null && dir != 0 && vfoBHz > 0;
        (string Label, long Hz)? want = null;
        if (on) want = (Sym(dir < 0 ? s.TrendSymbolLeft : s.TrendSymbolRight, dir < 0 ? "\u25C4" : "\u25BA") + Suffix, (long)Math.Round(vfoBHz + dir * 150));
        if (want == _trendSent) return;
        if ((DateTime.UtcNow - _trendLast).TotalMilliseconds < 250 && want != null) return;
        if (_trendSent is { } old) { Del(old.Label); _trendSent = null; }
        if (want is { } w) { r!.SendSpot(w.Label, w.Hz, "cw", s.TrendColor, "Trend JNR_SKM"); _trendSent = w; }
        _trendLast = DateTime.UtcNow;
    }

    private bool Connected => _radio()?.IsConnected == true;
    private void Del(string label) => _radio()?.DeleteSpot(label);

    // ---- spot log (AppData\JNR_SKM\spots.log): every spot sent and removed, with the reason ----
    public static string LogPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JNR_SKM", $"spots{AppSettings.SessionSuffix}.log");
    private static System.IO.StreamWriter? _log;
    private static readonly object _logLock = new();
    public static void Log(string line)
    {
        lock (_logLock)
            try
            {
                if (_log == null)
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LogPath)!);
                    _log = new System.IO.StreamWriter(LogPath, false, System.Text.Encoding.UTF8) { AutoFlush = true };
                }
                _log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {line}");
            }
            catch { }
    }
    private static string Ago(DateTime t) => ((DateTime.UtcNow - t).TotalSeconds).ToString("0", CultureInfo.InvariantCulture) + " s";

    /// <summary>Delete one spot (a busted copy replaced by the right call, a speed that stays too high).</summary>
    public void Remove(string label, double nearHz, string reason = "")
    {
        label = Sanitize(label);
        lock (_lock)
        {
            if (!_sent.TryGetValue(label, out var v) || Math.Abs(v.freq - nearHz) > 300) return;
            _sent.Remove(label);
            _chanOf.Remove(label);
            Log($"- {label} {v.freq / 1000:F2}: {reason} (inviato {Ago(v.sent)} fa, sentito {Ago(v.heard)} fa)");
        }
        Del(label);
    }

    /// <summary>The decoder channel that produced these spots is still on the air.</summary>
    public void TouchChannel(int channelId, double freqHz)
    {
        if (channelId < 0) return;
        var now = DateTime.UtcNow;
        lock (_lock)
            foreach (var kv in _chanOf.Where(kv => kv.Value == channelId).ToList())
                if (_sent.TryGetValue(kv.Key, out var v) && Math.Abs(v.freq - freqHz) < 300)
                    _sent[kv.Key] = (v.freq, v.sent, v.five, now);
    }

    public bool MarkersShown => _markersShown;
    /// <summary>MASTER.DTA lookup (RBN option "only calls in MASTER.DTA").</summary>
    public Func<string, bool>? IsKnown { get; set; }

    /// <summary>"iu4jnr" → "IU4JNR-#", the spotter name RBN expects from a skimmer node.</summary>
    public static string RbnSpotter(string call)
    {
        string c = call.Trim().ToUpperInvariant();
        int i = c.IndexOf('-');
        if (i > 0) c = c[..i];
        return c + "-#";
    }

    public void Spot(string label, double freqHz, SigMode mode, bool fiveNn, double snrDb, double wpm, bool cq = false, int channelId = -1)
    {
        var s = _settings();
        if (fiveNn && !s.Spot5nn) fiveNn = false;
        label = Sanitize(label);
        if (label.Length == 0) return;
        if (mode == SigMode.Cw && wpm > SkimmerEngine.DefaultMaxWpm) return;   // faster than 44 WPM: noise, not a station
        var now = DateTime.UtcNow;
        bool dropAnon = false;
        var busted = new List<string>();
        lock (_lock)
        {
            if (_sent.TryGetValue(label, out var old) && Math.Abs(old.freq - freqHz) < 40 &&
                ((old.five == fiveNn && (now - old.sent).TotalSeconds < (fiveNn ? 30 : 90)) || (old.five && !fiveNn && (now - old.sent).TotalSeconds < 60)))
                return;
            bool fresh = !_sent.ContainsKey(label);
            _sent[label] = (freqHz, now, fiveNn, now);
            if (channelId >= 0)
            {
                // a busted copy spotted earlier by the same channel (RA6LIE for RA6LUU) goes; another station
                // sharing the channel in a pile-up (the DX and its callers) stays
                foreach (var kv in _chanOf.Where(kv => kv.Value == channelId && kv.Key != label && CloseCall(kv.Key, label)).ToList())
                {
                    if (_sent.TryGetValue(kv.Key, out var bv))
                        Log($"- {kv.Key} {bv.freq / 1000:F2}: copia sbagliata, sostituita da {label} (inviato {Ago(bv.sent)} fa)");
                    _sent.Remove(kv.Key); _chanOf.Remove(kv.Key); busted.Add(kv.Key);
                }
                _chanOf[label] = channelId;
            }
            if (fresh) Log(string.Format(CultureInfo.InvariantCulture, "+ {0} {1:F2} {2:0} dB {3:0} WPM{4}{5}", label, freqHz / 1000, snrDb, wpm,
                fiveNn ? " 5NN" : "", channelId >= 0 ? $" canale {channelId}" : ""));
            // a generic "5NN" marker is replaced by the real callsign once it is known
            if (label != "5NN" && _sent.TryGetValue("5NN", out var anon) && Math.Abs(anon.freq - freqHz) < 50)
            {
                _sent.Remove("5NN");
                dropAnon = true;
            }
        }

        foreach (var b in busted) Del(b);
        if (fiveNn)
        {
            var prev = _last5;
            _last5 = (label, label == "5NN", freqHz, mode, snrDb, wpm, now);
            if (prev is { } pv && pv.Label != label) Retire5nn(pv);
        }
        var radio = _radio();
        bool toRadio = s.SendSpots && radio != null && radio.IsConnected && (radio.Kind != "Flex" || s.FlexSendSpots);
        if (toRadio)
        {
            if (dropAnon) radio.DeleteSpot("5NN");
            int argb = fiveNn ? s.Color5nn : mode == SigMode.Cw ? s.ColorCw : s.ColorRtty;
            string m = mode == SigMode.Cw ? "cw" : "rtty";
            string text = fiveNn
                ? "5NN JNR_SKM"
                : mode == SigMode.Cw
                    ? string.Format(CultureInfo.InvariantCulture, "JNR_SKM {0:0} dB {1:0} wpm", snrDb, wpm)
                    : string.Format(CultureInfo.InvariantCulture, "JNR_SKM {0:0} dB", snrDb);
            radio.SendSpot(label, freqHz, m, argb, text);
        }

        bool rbnOk = !s.RbnEnabled || (label != "5NN" && (!s.RbnOnlyMaster || (IsKnown?.Invoke(label) ?? false)));
        if (_telnet != null && s.TelnetEnabled && label != "5NN" && rbnOk)
        {
            if (s.RbnEnabled)
            {
                // CW Skimmer / Skimmer Server line, as the RBN Aggregator reads it: SNR first, no mode, CQ or DE
                // the same call goes to the Aggregator again only after 10 minutes, or when it has moved by 200 Hz or more
                var r = (freqHz, mode, snrDb, wpm, cq || fiveNn, now);
                lock (_lock)
                {
                    if (!RbnDue(label, freqHz, now)) return;
                    _rbn[label] = r;
                }
                SendRbn(s, label, r);
                return;
            }
            string comment = mode == SigMode.Cw
                ? string.Format(CultureInfo.InvariantCulture, "CW {0,3:0} dB {1,3:0} WPM {2}", snrDb, wpm, fiveNn ? "5NN" : cq ? "CQ" : "")
                : string.Format(CultureInfo.InvariantCulture, "RTTY {0,3:0} dB 45 BPS {1}", snrDb, fiveNn ? "599" : cq ? "CQ" : "");
            string spotter = s.RbnEnabled && !string.IsNullOrWhiteSpace(s.RbnCall)
                ? RbnSpotter(s.RbnCall)
                : string.IsNullOrWhiteSpace(s.TelnetSpotter) ? "JNRSKM-#" : s.TelnetSpotter.Trim().ToUpperInvariant();
            _telnet.Broadcast(TelnetServer.FormatSpot(spotter, freqHz, label, comment.TrimEnd(), now));
        }
    }

    private readonly Dictionary<string, (double freq, SigMode mode, double snr, double wpm, bool cq, DateTime last)> _rbn = new();

    /// <summary>RBN: minimum time and frequency change before the same call is sent to the Aggregator again.</summary>
    public static readonly TimeSpan RbnRepeat = TimeSpan.FromMinutes(10);
    public const double RbnMoveHz = 200;

    private bool RbnDue(string label, double freqHz, DateTime now) =>
        !_rbn.TryGetValue(label, out var p) || now - p.last >= RbnRepeat || Math.Abs(freqHz - p.freq) >= RbnMoveHz;

    private void SendRbn(AppSettings s, string label, (double freq, SigMode mode, double snr, double wpm, bool cq, DateTime last) r)
    {
        string comment = TelnetServer.SkimmerComment(r.snr, r.mode == SigMode.Cw ? r.wpm : 45, r.mode == SigMode.Rtty, r.cq ? "CQ" : "DE");
        string spotter = !string.IsNullOrWhiteSpace(s.RbnCall) ? RbnSpotter(s.RbnCall)
                       : string.IsNullOrWhiteSpace(s.TelnetSpotter) ? "JNRSKM-#" : s.TelnetSpotter.Trim().ToUpperInvariant();
        _telnet!.Broadcast(TelnetServer.FormatSpot(spotter, r.freq, label, comment, DateTime.UtcNow));
    }

    public bool Has(string label)
    {
        label = Sanitize(label);
        lock (_lock) return _sent.ContainsKey(label);
    }

    /// <summary>Another channel within 300 Hz still decodes this call at a sane speed: the spot belongs to that one,
    /// so a weak ghost of the station (wild speed, a busted copy) must not delete it.</summary>
    public static bool StillHeard(IEnumerable<ChannelView> snap, string call, double freqHz, int exceptId) =>
        snap.Any(c => c.Id != exceptId && !c.TooFast && c.LastCharAgo <= 30 && Math.Abs(c.FreqHz - freqHz) < 300 &&
                      (c.Callsign == call || ContainsCall(c.Text.Length > 160 ? c.Text[^160..] : c.Text, call)));

    /// <summary>Spots within 100 Hz of an active channel whose call appears in the last part of that channel's text
    /// (e.g. the DX sending "HA8RD 5NN TU VK6LW") are kept alive as still on the air.</summary>
    public void TouchHeard(double freqHz, string text)
    {
        string tail = text.Length > 160 ? text[^160..] : text;
        var now = DateTime.UtcNow;
        lock (_lock)
            foreach (var k in _sent.Keys.ToList())
            {
                var v = _sent[k];
                if (k == "5NN" || Math.Abs(v.freq - freqHz) > 100 || !ContainsCall(tail, k)) continue;
                _sent[k] = (v.freq, v.sent, v.five, now);
            }
    }

    /// <summary>Two readings of the same callsign: related (TextAnalyzer) or same length with at most two characters different.</summary>
    internal static bool CloseCall(string a, string b)
    {
        if (TextAnalyzer.Related(a, b)) return true;
        if (a.Length != b.Length || a.Length < 4 || a[..2] != b[..2]) return false;
        int d = 0;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) d++;
        return d <= 2;
    }

    private static bool ContainsCall(string text, string call)
    {
        for (int i = text.IndexOf(call, StringComparison.Ordinal); i >= 0; i = text.IndexOf(call, i + 1, StringComparison.Ordinal))
        {
            bool startOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            int e = i + call.Length;
            bool endOk = e >= text.Length || !char.IsLetterOrDigit(text[e]);
            if (startOk && endOk) return true;
        }
        return false;
    }

    /// <summary>The station with this label is still transmitting (called with the decoder's activity).</summary>
    public void Touch(string label, double freqHz)
    {
        label = Sanitize(label);
        lock (_lock)
            if (_sent.TryGetValue(label, out var v) && Math.Abs(v.freq - freqHz) < 300)
                _sent[label] = (v.freq, v.sent, v.five, DateTime.UtcNow);
        // RBN: a station still on the air is reported again every 10 minutes, as CW Skimmer does
        var s = _settings();
        (double freq, SigMode mode, double snr, double wpm, bool cq, DateTime last) r;
        lock (_lock)
        {
            if (!s.RbnEnabled || _telnet == null || !s.TelnetEnabled || !_rbn.TryGetValue(label, out r) ||
                !RbnDue(label, freqHz, DateTime.UtcNow)) return;
            r = (freqHz, r.mode, r.snr, r.wpm, r.cq, DateTime.UtcNow);
            _rbn[label] = r;
        }
        SendRbn(s, label, r);
    }

    /// <summary>Delete spots older than the configured lifetime, or whose station has been silent too long.</summary>
    public void Expire()
    {
        var s = _settings();
        lock (_lock) foreach (var k in _rbn.Where(kv => DateTime.UtcNow - kv.Value.last > TimeSpan.FromHours(1)).Select(kv => kv.Key).ToList()) _rbn.Remove(k);
        var life = TimeSpan.FromMinutes(Math.Max(1, s.SpotLifetimeMin));
        int silenceSec = s.EffectiveSilenceSec;
        var silence = TimeSpan.FromSeconds(silenceSec);
        var now = DateTime.UtcNow;
        List<string> old;
        lock (_lock)
        {
            // with the silence rule on, a spot lives as long as its station keeps transmitting
            old = _sent.Where(kv => silenceSec > 0 ? now - kv.Value.heard > silence : now - kv.Value.sent > life)
                .Select(kv => kv.Key).ToList();
            foreach (var k in old)
            {
                var v = _sent[k];
                Log(silenceSec > 0
                    ? $"- {k} {v.freq / 1000:F2}: silenzio oltre {silenceSec} s ({(s.IsTest ? "TEST" : "Nor/DXPed")}; inviato {Ago(v.sent)} fa, sentito {Ago(v.heard)} fa)"
                    : $"- {k} {v.freq / 1000:F2}: durata {s.SpotLifetimeMin} min scaduta");
                _sent.Remove(k);
                _chanOf.Remove(k);
            }
        }
        foreach (var k in old) Del(k);
    }

    /// <summary>Delete every spot created by SunSkim, markers included (other spots are left alone).</summary>
    public void DeleteAll()
    {
        List<string> all;
        lock (_lock) { all = _sent.Keys.ToList(); _sent.Clear(); _chanOf.Clear(); }
        if (all.Count > 0) Log($"- tutti gli spot ({all.Count}): pulisci / chiusura / cambio radio");
        foreach (var k in all) Del(k);
        UpdateMarkers(false, 0, 0);
        UpdateFiveNnMarks(Array.Empty<(double, int)>());
        UpdateTrend(0, 0);
    }

    /// <summary>Connection lost: the radio no longer has our spots.</summary>
    public void Forget()
    {
        lock (_lock) _sent.Clear();
        _markersShown = false;
        _marksSent.Clear(); _trendSent = null;
    }

    /// <summary>
    /// Shows two markers on the SunSDR2 panorama at the start and end of the decoding window while split is active,
    /// and deletes them when split is turned off.
    /// </summary>
    public void UpdateMarkers(bool splitActive, double lo, double hi)
    {
        var s = _settings();
        bool want = splitActive && s.ShowSplitMarkers && Connected && hi > lo && lo > 0;
        string start = MarkerLabel(s.MarkerStart, "["), end = MarkerLabel(s.MarkerEnd, "]");
        if (!want)
        {
            if (_markersShown)
            {
                Del(_mStart); Del(_mEnd);
                _markersShown = false;
            }
            return;
        }
        if (_markersShown && Math.Abs(lo - _mLo) < 5 && Math.Abs(hi - _mHi) < 5 && start == _mStart && end == _mEnd) return;
        if (_markersShown && (DateTime.UtcNow - _mLast).TotalMilliseconds < 250) return;
        if (_markersShown) { Del(_mStart); Del(_mEnd); }
        var r = _radio()!;
        r.SendSpot(start, lo, "cw", s.ColorMarker, L.T("Inizio finestra JNR_SKM"));
        r.SendSpot(end, hi, "cw", s.ColorMarker, L.T("Fine finestra JNR_SKM"));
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
