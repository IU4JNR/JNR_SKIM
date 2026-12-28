using System;
using System.Globalization;
using System.Threading;

namespace SunSkim;

/// <summary>Running RMS level of the IQ stream (dBFS) and its sample rate.</summary>
public sealed class IqLevelMeter
{
    public volatile int Rate;
    private double _ms = -1;
    public double LevelDb => _ms <= 0 ? double.NegativeInfinity : 10 * Math.Log10(_ms);
    public double Peak { get; private set; }

    // IQ continuity: samples received against the nominal rate over 5 s windows. Missing IQ breaks the Morse timing,
    // so some stations are not decoded even when strong.
    private long _winSamples;
    private DateTime _winStart = DateTime.MinValue;
    /// <summary>Share of IQ samples received in the last 5 s window (1 = none missing; 0 = not measured yet).</summary>
    public volatile float Received;

    public void Update(float[] iq, int rate)
    {
        var now = DateTime.UtcNow;
        if (rate != Rate || _winStart == DateTime.MinValue) { _winStart = now; _winSamples = 0; Received = 0; }
        else
        {
            _winSamples += iq.Length / 2;
            double sec = (now - _winStart).TotalSeconds;
            if (sec >= 5)
            {
                float r = (float)Math.Min(1.0, _winSamples / (rate * sec));
                if (r < 0.97f && Received >= 0.97f)
                    SpotManager.Log($"IQ: ricevuto il {r * 100:0}% dei campioni a {rate / 1000} kHz negli ultimi {sec:0} s (flusso IQ incompleto)");
                Received = r;
                _winStart = now; _winSamples = 0;
            }
        }
        Rate = rate;
        double sum = 0, pk = 0;
        for (int i = 0; i < iq.Length; i++) { double v = iq[i]; sum += v * v; if (Math.Abs(v) > pk) pk = Math.Abs(v); }
        double ms = sum / Math.Max(1, iq.Length / 2);
        _ms = _ms < 0 ? ms : 0.8 * _ms + 0.2 * ms;
        Peak = pk;
    }

    public override string ToString() =>
        Rate == 0 ? "IQ --" : $"IQ {Rate / 1000} kHz {(double.IsFinite(LevelDb) ? LevelDb.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "-inf")} dB" +
                              (Received > 0 && Received < 0.97f ? $" · IQ {L.T("ricevuto")} {Received * 100:0}%" : "");
}

/// <summary>A radio that supplies an IQ stream and accepts spots / tuning (TCI or SmartSDR).</summary>
/// <summary>A receiver slice (SmartSDR slice A, B, C ...; TCI VFO A and B).</summary>
public readonly record struct RadioSlice(string Name, double Hz, bool Tx);

public interface IRadioSource : IDisposable
{
    /// <summary>The slices the radio has now, in order. Default: VFO A, and VFO B when split is on.</summary>
    System.Collections.Generic.IReadOnlyList<RadioSlice> Slices => Split
        ? new[] { new RadioSlice("A", VfoAHz, false), new RadioSlice("B", VfoBHz, true) }
        : new[] { new RadioSlice("A", VfoAHz, true) };

    string Kind { get; }                 // "TCI" / "Flex"
    bool IsConnected { get; }
    bool IqRunning { get; }
    string LastError { get; }
    string DeviceName { get; }
    string Endpoint { get; }
    string Diagnostics { get; }
    IqLevelMeter IqLevel { get; }
    double DdsHz { get; }                // centre of the IQ stream
    double VfoAHz { get; }
    double VfoBHz { get; }
    bool Split { get; }

    event Action<bool>? ConnectionChanged;
    event Action<float[], int, int>? IqReceived;   // interleaved IQ, nComplex, sampleRate

    void Start();
    void Stop();
    void SendSpot(string label, double freqHz, string mode, int argb, string text);
    void DeleteSpot(string label);
    /// <summary>vfo 0 = VFO A / RX slice, 1 = VFO B / TX slice.</summary>
    void Tune(int vfo, double freqHz);
    void Flush();
}

/// <summary>Expert Electronics TCI (SunSDR2 / ExpertSDR3).</summary>
public sealed class TciRadio : IRadioSource
{
    private readonly TciClient _c = new();
    private readonly Func<AppSettings> _s;
    private int _rx;
    private volatile bool _iq;
    private DateTime _connectedAt;
    private Timer? _timer;
    private string _device = "";

    public TciRadio(Func<AppSettings> settings)
    {
        _s = settings;
        _c.ConnectionChanged += up =>
        {
            _iq = false;
            if (up) _connectedAt = DateTime.UtcNow;
            ConnectionChanged?.Invoke(up);
        };
        _c.CommandReceived += OnCommand;
        _c.IqReceived += (iq, n, fs, rx) =>
        {
            if (rx != _rx) return;
            _iq = true;
            IqLevel.Update(iq, fs);
            IqReceived?.Invoke(iq, n, fs);
        };
    }

    public string Kind => "TCI";
    public bool IsConnected => _c.IsConnected;
    public bool IqRunning => _iq && _c.IsConnected;
    public string LastError => _c.LastError;
    public string DeviceName => _device;
    public string Endpoint { get; private set; } = "";
    public string Diagnostics => "";
    public IqLevelMeter IqLevel { get; } = new();
    public double DdsHz { get; private set; }
    public double VfoAHz { get; private set; }
    public double VfoBHz { get; private set; }
    public bool Split { get; private set; }
    public TciClient Client => _c;

    public event Action<bool>? ConnectionChanged;
    public event Action<float[], int, int>? IqReceived;

    public void Start()
    {
        var s = _s();
        _rx = s.Receiver;
        _c.SwapIq = s.SwapIq;
        Endpoint = $"{s.Host}:{s.Port}";
        _c.Start(s.Host, s.Port);
        _timer ??= new Timer(_ =>
        {
            // start IQ even if the server never sent "ready;" (older TCI versions)
            if (_c.IsConnected && !_iq && (DateTime.UtcNow - _connectedAt).TotalSeconds > 3)
            {
                _connectedAt = DateTime.UtcNow;
                StartIq();
            }
        }, null, 1000, 1000);
    }

    public void Stop()
    {
        if (_c.IsConnected)
        {
            _c.Send($"iq_stop:{_rx};");
            _c.Flush();
        }
        _c.Stop();
        _iq = false;
    }

    private void StartIq()
    {
        _c.Send($"iq_samplerate:{_s().IqSampleRate};");
        _c.Send($"iq_start:{_rx};");
    }

    private void OnCommand(string name, string[] a)
    {
        switch (name)
        {
            case "device":
                if (a.Length > 0) _device = a[0];
                break;
            case "protocol":
                if (a.Length > 0 && _device.Length == 0) _device = string.Join(" ", a);
                break;
            case "dds":
                if (a.Length >= 2 && TciClient.ParseI(a[0]) == _rx) DdsHz = TciClient.ParseD(a[1]);
                break;
            case "vfo":
                if (a.Length >= 3 && TciClient.ParseI(a[0]) == _rx)
                {
                    int ch = TciClient.ParseI(a[1]);
                    double f = TciClient.ParseD(a[2]);
                    if (ch == 0) VfoAHz = f; else if (ch == 1) VfoBHz = f;
                }
                break;
            case "split_enable":
                if (a.Length >= 2 && TciClient.ParseI(a[0]) == _rx) Split = TciClient.ParseB(a[1]);
                break;
            case "ready":
                StartIq();
                _c.Send($"split_enable:{_rx};");  // query current state
                break;
        }
    }

    /// <summary>
    /// ExpertSDR stops showing spots when a spot carries a character outside ASCII, so symbols are sent as plain ASCII:
    /// arrows become &lt; &gt; &lt;= =&gt; -&gt; and the down arrow a "v". Anything else outside ASCII becomes '?'.
    /// </summary>
    public static string ToAscii(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
            switch (c)
            {
                case '\u25BC': sb.Append('v'); break;
                case '\u25C4': sb.Append('<'); break;
                case '\u25BA': sb.Append('>'); break;
                case '\u21D0': sb.Append("<="); break;
                case '\u21D2': sb.Append("=>"); break;
                case '\u27BD': sb.Append("->"); break;
                case '\u200B': break;
                default: sb.Append(c < 128 ? c : '?'); break;
            }
        return sb.ToString();
    }

    public void SendSpot(string label, double freqHz, string mode, int argb, string text) =>
        _c.Send(string.Format(CultureInfo.InvariantCulture, "spot:{0},{1},{2},{3},{4};",
            ToAscii(label), mode, (long)Math.Round(freqHz), unchecked((uint)argb), ToAscii(text)));

    public void DeleteSpot(string label) => _c.Send($"spot_delete:{ToAscii(label)};");

    public void Tune(int vfo, double freqHz)
    {
        _c.Send(string.Format(CultureInfo.InvariantCulture, "vfo:{0},{1},{2};", _rx, vfo, (long)Math.Round(freqHz)));
        if (vfo == 0) VfoAHz = freqHz; else VfoBHz = freqHz;     // the VFO line moves at once, the radio confirms later
    }

    public void Flush() => _c.Flush();

    public void Dispose()
    {
        _timer?.Dispose();
        Stop();
    }
}
