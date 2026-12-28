using System;
using System.IO;
using System.Text.Json;

namespace SunSkim;

public sealed class AppSettings
{
    // radio source: "Tci" (SunSDR2 / ExpertSDR3), "Flex" (FlexRadio SmartSDR, DAX IQ) or "SdrConnect" (SDRplay)
    public string Source { get; set; } = "Tci";
    public string FlexHost { get; set; } = "";        // empty = automatic discovery
    public int FlexPort { get; set; } = 4992;
    public int FlexUdpPort { get; set; } = 0;         // 0 = automatic
    public int FlexDiscoveryPort { get; set; } = 4992;
    public int FlexDaxIqChannel { get; set; } = 1;
    // SDRconnect (SDRplay) WebSocket API
    public string SdrcHost { get; set; } = "127.0.0.1";
    public int SdrcPort { get; set; } = 5454;
    public int SdrcIqKHz { get; set; } = 192;          // width of the band decoded around the VFO

    // TCI
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 40001;
    public int Receiver { get; set; } = 0;
    public int IqSampleRate { get; set; } = 48000;
    public bool SwapIq { get; set; } = false;
    public bool AutoConnect { get; set; } = true;

    // decoding
    public string Mode { get; set; } = "Cw";          // Cw, Rtty, Both
    public int SplitBwHz { get; set; } = 2000;
    public int SplitOffsetHz { get; set; } = 500;
    public int SpanHz { get; set; } = 0;              // non-split span, 0 = whole IQ band
    public double ThresholdDb { get; set; } = 13;
    public int MaxChannels { get; set; } = 60;
    public int LingerSec { get; set; } = 20;
    public bool RttyReverse { get; set; } = false;
    public int CallRepeats { get; set; } = 2;
    public int DuplicateCallHz { get; set; } = 200;

    // country filter (cty.dat)
    public bool CountryFilter { get; set; } = false;
    public System.Collections.Generic.List<string> AllowedCountries { get; set; } = new();
    public bool ShowUnknownCountry { get; set; } = false;
    public string CountryPresetName { get; set; } = "";   // preset last recalled or saved (shown in the tooltip)
    public string CtyUrl { get; set; } = "https://www.country-files.com/cty/cty.dat";
    public int CtyAutoUpdateDays { get; set; } = 7;      // 0 = only manual download

    // updates
    public bool CheckDataUpdates { get; set; } = true;   // look for newer MASTER.DTA / cty.dat on the servers
    public bool CheckProgramUpdates { get; set; } = true; // look for a new JNR_SKM release on GitHub

    // external DX cluster, relayed through the telnet server
    public bool ClusterEnabled { get; set; } = false;
    public string ClusterHost { get; set; } = "";
    public int ClusterPort { get; set; } = 7300;
    public string ClusterLogin { get; set; } = "";
    public string ClusterCommands { get; set; } = "";       // sent after login, separated by ';'
    public bool ClusterUseCountryFilter { get; set; } = true;
    public int CwBandwidthHz { get; set; } = 100;
    public int RttyBandwidthHz { get; set; } = 80;
    public double MinSnrDb { get; set; } = 11;
    public bool ShowSliceWindows { get; set; } = true;   // one decoding window per radio slice
    public System.Collections.Generic.List<SliceWinCfg> SliceWindows { get; set; } = new();
    public bool UseDeepCw { get; set; } = true;       // CW text from the DeepCW neural network (falls back to the classic decoder)
    public int DeepCwMaxChannels { get; set; } = 24;
    public int DeepCwMinSnrDb { get; set; } = 7;      // slice windows: no DeepCW text below this signal level
    public int GhostFilter { get; set; } = 1;          // 0 off, 1 normale, 2 forte
    public bool UseBandLimits { get; set; } = true;
    public string CwSegments { get; set; } =
        "1810-1840, 3500-3580, 5351-5354, 7000-7040, 10100-10130, 14000-14070, 18068-18095, 21000-21070, 24890-24915, 28000-28070, 50000-50100";
    public string RttySegments { get; set; } =
        "1838-1843, 3570-3620, 7035-7100, 10130-10150, 14070-14150, 18095-18110, 21070-21150, 24915-24930, 28070-28200, 50300-50400";

    // MASTER.DTA (Super Check Partial)
    public bool UseMaster { get; set; } = true;
    public bool OnlyMasterCalls { get; set; } = false;
    public string MasterUrl { get; set; } = "https://www.supercheckpartial.com/MASTER.DTA";
    public string MasterPath { get; set; } = "";      // empty = %APPDATA%\SunSkim\MASTER.DTA
    public int MasterAutoUpdateDays { get; set; } = 0; // 0 = only manual download

    // split window markers on the SunSDR2 panorama
    public bool ShowSplitMarkers { get; set; } = true;
    public string MarkerStart { get; set; } = "[";
    public string MarkerEnd { get; set; } = "]";
    // last three 5NN on the panadapter, and the Trend Bar (which side of VFO B the DX is answering)
    public bool ShowFiveNnMarks { get; set; } = true;
    public string FiveNnSymbol { get; set; } = "\u25BC";      // down arrow
    public int FiveNnLifeMin { get; set; } = 5;
    public bool TrendBar { get; set; } = false;
    public bool MarksToRadio { get; set; } = false;   // experimental: also draw the 5NN markers on the radio panadapter
    public bool TrendToRadio { get; set; } = false;   // experimental: also draw the Trend Bar on the radio panadapter
    public int TrendColor { get; set; } = unchecked((int)0xFFFF0000);     // Trend Bar arrows
    public string TrendSymbolLeft { get; set; } = "\u25C4";
    public string TrendSymbolRight { get; set; } = "\u25BA";
    public int FiveNnFontSize { get; set; } = 14;     // size of the 5NN arrows on the waterfall
    public int TrendFontSize { get; set; } = 14;      // size of the Trend Bar arrows on the waterfall
    public int Spot5nnSec { get; set; } = 30;       // a 5NN spot on the radio goes after this time, or when a newer one appears
    // Ham Alert: alerts to the phone through a Telegram bot
    public bool HamAlertEnabled { get; set; } = false;
    public string HamAlertToken { get; set; } = "";
    public string HamAlertChatId { get; set; } = "";
    public bool HamAlert5nnSlice { get; set; } = true;
    public bool HamAlert5nnChannel { get; set; } = true;
    public bool HamAlertWanted { get; set; } = true;
    public string HamAlertWantedList { get; set; } = "";
    public bool HamAlertLink { get; set; } = true;
    public bool HamAlertSlow { get; set; } = true;
    public int HamAlertMinIntervalSec { get; set; } = 10;
    public int HamAlertQueueMin { get; set; } = 5;
    public int ColorMarker { get; set; } = unchecked((int)0xFFFFD700);

    // telnet spot server (Log4OM, N1MM, ...)
    public bool TelnetEnabled { get; set; } = true;
    public int TelnetPort { get; set; } = 7300;
    public string TelnetSpotter { get; set; } = "JNRSKM-#";
    public bool TelnetAllowRemote { get; set; } = true;

    // spots
    public bool SendSpots { get; set; } = true;
    public bool Spot5nn { get; set; } = true;
    public bool FlexSendSpots { get; set; } = true;       // spots on the SmartSDR panadapter
    /// <summary>"DXPED" (spots deleted after SpotSilenceSec of silence, split/5NN on) or "TEST" (contest: only stations calling
    /// CQ/TEST/QRZ are spotted, white border after TestWarnSec of silence, deleted TestDeleteSec later, split/5NN off).</summary>
    public string OperatingMode { get; set; } = "DXPED";
    public int TestWarnSec { get; set; } = 30;
    public int TestDeleteSec { get; set; } = 10;
    public bool IsTest => string.Equals(OperatingMode, "TEST", StringComparison.OrdinalIgnoreCase);
    /// <summary>Seconds of silence after which a spot goes, for the current mode (0 = never).</summary>
    public int EffectiveSilenceSec => IsTest ? TestWarnSec + TestDeleteSec : SpotSilenceSec;

    // RBN Aggregator output (telnet server behaves like CW Skimmer; excludes the external cluster)
    public bool RbnEnabled { get; set; } = false;
    public string RbnCall { get; set; } = "";
    public bool RbnOnlyMaster { get; set; } = false;
    public string RbnGrid { get; set; } = "";            // locator shown in the skimmer banner (e.g. JN54AB)

    /// <summary>Rows of callsigns under the waterfall (1–12).</summary>
    public int LabelRows { get; set; } = 3;
    /// <summary>"SIDE" = menu in two columns beside the waterfall, "BAR" = auto-hiding bar at the top.</summary>
    public string MenuStyle { get; set; } = "SIDE";
    /// <summary>Version whose "What's new" window was already shown.</summary>
    public string LastSeenVersion { get; set; } = "";
    public int SpotSilenceSec { get; set; } = 60;         // delete the spot when the call is silent this long (0 = off)
    public int SpotLifetimeMin { get; set; } = 10;

    // display
    public string Language { get; set; } = "";       // "" = automatic (installer / Windows), "it", "en"
    public bool AlwaysOnTop { get; set; } = true;
    public float FontSize { get; set; } = 9.5f;
    public bool Beep5nn { get; set; } = false;
    public int FiveNnHoldSec { get; set; } = 20;
    public int ColorCw { get; set; } = unchecked((int)0xFF40E070);
    public int ColorRtty { get; set; } = unchecked((int)0xFF40C8FF);
    public int Color5nn { get; set; } = unchecked((int)0xFFFF3030);
    public int WinX { get; set; } = int.MinValue;
    public int WinY { get; set; } = int.MinValue;
    public int WinW { get; set; } = 0;
    public int WinH { get; set; } = 0;
    /// <summary>2 = window at the top of the screen (from 1.2): older saved positions are not used.</summary>
    public int WindowLayout { get; set; } = 0;

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JNR_SKM");
    private static string OldDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunSkim");

    /// <summary>First start after the rename SunSkim -> JNR_SKM: copy settings and MASTER.DTA to the new folder.</summary>
    private static void Migrate()
    {
        try
        {
            if (Directory.Exists(Dir) || !Directory.Exists(OldDir)) return;
            Directory.CreateDirectory(Dir);
            foreach (var f in Directory.GetFiles(OldDir))
                if (!f.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                    File.Copy(f, Path.Combine(Dir, Path.GetFileName(f)), false);
        }
        catch { }
    }
    /// <summary>Session number of this running copy (1 = first). Each session has its own settings file.</summary>
    public static int Session { get; set; } = 1;
    public static string SessionSuffix => Session <= 1 ? "" : "_" + Session;
    private static string FilePathFor(int session) => Path.Combine(Dir, session <= 1 ? "settings.json" : $"settings_{session}.json");
    private static string FilePath => FilePathFor(Session);

    public static AppSettings Load()
    {
        Migrate();
        try
        {
            if (!File.Exists(FilePath) && Session > 1)
                return NewSession();
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
                if (s.TelnetSpotter == "SUNSKIM-#") s.TelnetSpotter = "JNRSKM-#";
                if (s.MasterPath.Contains(Path.DirectorySeparatorChar + "SunSkim" + Path.DirectorySeparatorChar)) s.MasterPath = "";
                return s;
            }
        }
        catch { /* corrupted file: defaults */ }
        return new AppSettings();
    }

    /// <summary>Settings for a new session: copy of session 1, with its own telnet port, DAX IQ channel, markers and window.</summary>
    private static AppSettings NewSession()
    {
        AppSettings s;
        try
        {
            var first = FilePathFor(1);
            s = File.Exists(first) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(first)) ?? new AppSettings() : new AppSettings();
        }
        catch { s = new AppSettings(); }
        int k = Session - 1;
        s.TelnetPort += k;
        s.FlexDaxIqChannel = Math.Clamp(s.FlexDaxIqChannel + k, 1, 4);
        s.MarkerStart = (s.MarkerStart.Length > 0 ? s.MarkerStart : "[") + Session;
        s.MarkerEnd = (s.MarkerEnd.Length > 0 ? s.MarkerEnd : "]") + Session;
        // arrows used to point toward VFO B: now they point toward the side where the DX answers
        if (s.TrendSymbolLeft == "-->" && s.TrendSymbolRight == "<--") { s.TrendSymbolLeft = "<--"; s.TrendSymbolRight = "-->"; }
        else if (s.TrendSymbolLeft == "==>" && s.TrendSymbolRight == "<==") { s.TrendSymbolLeft = "\u21D0"; s.TrendSymbolRight = "\u21D2"; }
        s.WinX = int.MinValue; s.WinY = int.MinValue; s.WinW = 0; s.WinH = 0;
        return s;
    }

    /// <summary>Language saved in the first session's settings (used before a session is chosen).</summary>
    public static string PeekLanguage()
    {
        try
        {
            var f = FilePathFor(1);
            if (File.Exists(f)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(f))?.Language ?? "";
        }
        catch { }
        return "";
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    /// <summary>Parses "14000-14070, 7000-7040" (kHz) into Hz ranges.</summary>
    public static System.Collections.Generic.List<(double lo, double hi)> ParseSegments(string? text)
    {
        var list = new System.Collections.Generic.List<(double lo, double hi)>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (var part in text.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var ab = part.Split('-');
            if (ab.Length != 2) continue;
            if (double.TryParse(ab[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double a) &&
                double.TryParse(ab[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double b) &&
                b > a)
                list.Add((a * 1000, b * 1000));
        }
        return list;
    }

    public string MasterFile => string.IsNullOrWhiteSpace(MasterPath) ? MasterDb.DefaultPath : MasterPath;

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this))!;
}

/// <summary>Saved look and place of one slice window.</summary>
public sealed class SliceWinCfg
{
    public string Name { get; set; } = "";
    public int X { get; set; } = int.MinValue;
    public int Y { get; set; } = int.MinValue;
    public int W { get; set; } = 340;
    public int H { get; set; } = 110;
    public int Back { get; set; } = unchecked((int)0xFF14181F);
    public int Fore { get; set; } = unchecked((int)0xFFE6E6E6);
    public string FontName { get; set; } = "Consolas";
    public float FontSize { get; set; } = 11f;
    public int OpacityPct { get; set; } = 100;
    public bool Topmost { get; set; } = false;
    public bool BlinkOn5nn { get; set; } = true;
    public string HotFontName { get; set; } = "Segoe UI";   // font of the callsign shown (bold) in the title bar
    public float HotFontSize { get; set; } = 10f;
    public int TitleColor { get; set; } = unchecked((int)0xFF9AA8BC);   // frequency and speed in the title bar
    public bool ColorCalls { get; set; } = true;       // callsigns in the text get their own colour
    public int CallColor { get; set; } = unchecked((int)0xFFFFB347);
}
