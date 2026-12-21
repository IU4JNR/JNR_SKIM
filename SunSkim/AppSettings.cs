using System;
using System.IO;
using System.Text.Json;

namespace SunSkim;

public sealed class AppSettings
{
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
    public double ThresholdDb { get; set; } = 10;
    public int MaxChannels { get; set; } = 40;
    public int LingerSec { get; set; } = 20;
    public bool RttyReverse { get; set; } = false;
    public int CallRepeats { get; set; } = 2;

    // spots
    public bool SendSpots { get; set; } = true;
    public bool Spot5nn { get; set; } = true;
    public int SpotLifetimeMin { get; set; } = 10;

    // display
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

    private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunSkim");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* corrupted file: defaults */ }
        return new AppSettings();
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

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this))!;
}
