using System;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// SDRplay SDRconnect (GUI or headless) through its WebSocket API (default port 5454): JSON text messages
/// {event_type, property, value} and binary frames that start with a 2-byte little-endian type
/// (1 = audio, 2 = IQ as signed 16-bit I,Q pairs, 3 = spectrum). The IQ stream at the device rate
/// (up to several MHz with "Full IQ") is mixed to the VFO and decimated to a skimmer-size band.
/// No split, no spots on the SDRconnect display; clicking a station tunes the VFO.
/// </summary>
public sealed class SdrConnectRadio : IRadioSource
{
    private readonly Func<AppSettings> _s;
    private CancellationTokenSource? _cts;
    private ClientWebSocket? _ws;
    private readonly SemaphoreSlim _send = new(1, 1);
    private volatile bool _connected, _iq;
    private readonly IqDecimator _dec = new();

    // what SDRconnect reports
    private double _devRate, _devCenter, _vfo;
    private bool _started = true, _canControl = true;
    private string _lastErr = "";

    // measured input rate (the IQ stream is not always at device_sample_rate)
    private long _rateSamples;
    private DateTime _rateT0 = DateTime.MinValue;
    private double _measured;

    public SdrConnectRadio(Func<AppSettings> settings) { _s = settings; }

    public string Kind => "SDRc";
    public bool IsConnected => _connected;
    public bool IqRunning => _iq && _connected;
    public string LastError => !_started ? L.T("SDRconnect: dispositivo fermo (premi Start in SDRconnect)") : _lastErr;
    public string DeviceName { get; private set; } = "SDRconnect";
    public string Endpoint { get; private set; } = "";
    public string Diagnostics =>
        string.Format(CultureInfo.InvariantCulture, "SDRconnect {0:0} kS/s → {1:0} kS/s, centro {2:0.000} kHz",
            InputRate / 1000, _dec.OutRate / 1000, _devCenter / 1000);
    public IqLevelMeter IqLevel { get; } = new();
    public double DdsHz => _dec.TuneHz > 0 ? _dec.TuneHz : _vfo;
    public double VfoAHz => _vfo;
    public double VfoBHz => _vfo;
    public bool Split => false;

    public event Action<bool>? ConnectionChanged;
    public event Action<float[], int, int>? IqReceived;

    private double InputRate => _devRate > 0 && (_measured <= 0 || _measured > 0.6 * _devRate) ? _devRate : _measured;

    public void Start()
    {
        Stop();
        var s = _s();
        Endpoint = $"{s.SdrcHost}:{s.SdrcPort}";
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => Loop(s.SdrcHost, s.SdrcPort, ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _ws?.Abort(); } catch { }
        _cts = null;
        if (_connected) { _connected = false; ConnectionChanged?.Invoke(false); }
        _iq = false;
    }

    private async Task Loop(string host, int port, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var ws = new ClientWebSocket();
                _ws = ws;
                using (var cto = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cto.CancelAfter(TimeSpan.FromSeconds(8));
                    await ws.ConnectAsync(new Uri($"ws://{host}:{port}/"), cto.Token).ConfigureAwait(false);
                }
                _connected = true; _lastErr = "";
                _rateT0 = DateTime.MinValue; _measured = 0; _rateSamples = 0;
                ConnectionChanged?.Invoke(true);
                foreach (var p in new[] { "device_sample_rate", "device_center_frequency", "device_vfo_frequency", "started", "can_control" })
                    await Send("get_property", p, "", ct).ConfigureAwait(false);
                await Send("iq_stream_enable", "", "true", ct).ConfigureAwait(false);

                var buf = new byte[1 << 20];
                var msg = new System.IO.MemoryStream();
                while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    msg.SetLength(0);
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close) throw new Exception(L.T("SDRconnect ha chiuso la connessione"));
                        msg.Write(buf, 0, r.Count);
                    } while (!r.EndOfMessage);
                    var data = msg.GetBuffer();
                    int len = (int)msg.Length;
                    if (r.MessageType == WebSocketMessageType.Text) OnText(Encoding.UTF8.GetString(data, 0, len));
                    else OnBinary(data, len);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _lastErr = ex.Message;
            }
            catch { }
            if (_connected) { _connected = false; _iq = false; ConnectionChanged?.Invoke(false); }
            try { await Task.Delay(3000, ct).ConfigureAwait(false); } catch { }
        }
    }

    private async Task Send(string evt, string prop, string value, CancellationToken ct)
    {
        var ws = _ws;
        if (ws == null || ws.State != WebSocketState.Open) return;
        string json = JsonSerializer.Serialize(new { event_type = evt, property = prop, value });
        var bytes = Encoding.UTF8.GetBytes(json);
        await _send.WaitAsync(ct).ConfigureAwait(false);
        try { await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false); }
        finally { _send.Release(); }
    }

    /// <summary>property_changed / get_property_response: {"event_type":..., "property":..., "value":...}</summary>
    internal void OnText(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string prop = root.TryGetProperty("property", out var p) ? p.GetString() ?? "" : "";
            string val = root.TryGetProperty("value", out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()) : "";
            double d = double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : double.NaN;
            switch (prop)
            {
                case "device_sample_rate": if (d > 0) _devRate = d; break;
                case "device_center_frequency": if (d > 0) _devCenter = d; break;
                case "device_vfo_frequency": if (d > 0) _vfo = d; break;
                case "started": _started = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                case "can_control": _canControl = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
            }
        }
        catch { /* not for us */ }
    }

    internal void OnBinary(byte[] data, int len)
    {
        if (len < 6 || BitConverter.ToUInt16(data, 0) != 2) return;           // 2 = IQ
        int n = (len - 2) / 4;
        // input rate as it really arrives (SDRconnect may send less than device_sample_rate)
        var now = DateTime.UtcNow;
        if (_rateT0 == DateTime.MinValue) { _rateT0 = now; _rateSamples = 0; }
        else
        {
            _rateSamples += n;
            double sec = (now - _rateT0).TotalSeconds;
            if (sec >= 2)
            {
                double m = _rateSamples / sec;
                // device_sample_rate is the truth; a stream clearly slower than that (no Full IQ) is measured.
                // A faster one is only a backlog arriving in a burst.
                _measured = _devRate > 0 && m > 0.6 * _devRate ? _devRate : Math.Round(m / 1000) * 1000;
                _rateT0 = now; _rateSamples = 0;
            }
        }
        double fs = InputRate;
        if (fs <= 0) return;
        // a stream at the full device rate is centred on device_center_frequency; a reduced one on the VFO
        bool full = _devRate > 0 && Math.Abs(fs - _devRate) < 0.1 * _devRate;
        double inCenter = full && _devCenter > 0 ? _devCenter : _vfo;
        var s = _s();
        var (iq, nOut, outRate) = _dec.Process(data, 2, n, fs, inCenter, _vfo, Math.Clamp(s.SdrcIqKHz, 24, 384) * 1000.0);
        if (nOut <= 0) return;
        _iq = true;
        IqLevel.Update(iq, (int)outRate);
        IqReceived?.Invoke(iq, nOut, (int)Math.Round(outRate));
    }

    public void SendSpot(string label, double freqHz, string mode, int argb, string text) { }   // SDRconnect has no spot display
    public void DeleteSpot(string label) { }

    public void Tune(int vfo, double freqHz)
    {
        if (!_canControl) { _lastErr = L.T("SDRconnect non permette il controllo (can_control = false)"); return; }
        _vfo = freqHz;
        _ = Send("set_property", "device_vfo_frequency", ((long)Math.Round(freqHz)).ToString(CultureInfo.InvariantCulture), CancellationToken.None);
    }

    public void Flush() { }
    public void Dispose() => Stop();
}

/// <summary>
/// Mixes an int16 IQ stream to a tuning centre and decimates it by an integer factor with a windowed-sinc
/// low-pass filter (only the kept samples are computed). The tuning centre follows the VFO in steps, so
/// the band stays put while the VFO moves inside it.
/// </summary>
public sealed class IqDecimator
{
    private float[] _taps = Array.Empty<float>();
    private float[] _hi = Array.Empty<float>(), _hq = Array.Empty<float>();
    private int _pos, _phase, _d = 1;
    private double _fs, _want;
    private double _rc = 1, _rs;            // mixer phasor (renormalised every block)
    public double OutRate { get; private set; }
    public double TuneHz { get; private set; }

    private void Design(double fs, double want)
    {
        _fs = fs; _want = want;
        _d = Math.Max(1, (int)Math.Floor(fs / want));
        OutRate = fs / _d;
        int n = _d == 1 ? 1 : Math.Min(1025, 16 * _d + 1);
        _taps = new float[n];
        double fc = 0.45 / _d, sum = 0;                 // pass ±0.45 of the output rate
        for (int i = 0; i < n; i++)
        {
            double k = i - (n - 1) / 2.0;
            double sinc = k == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * k) / (Math.PI * k);
            double w = n == 1 ? 1 : 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (n - 1));
            _taps[i] = (float)(sinc * w); sum += sinc * w;
        }
        for (int i = 0; i < n; i++) _taps[i] = (float)(_taps[i] / sum);
        _hi = new float[n * 2]; _hq = new float[n * 2]; _pos = 0; _phase = 0;
    }

    /// <returns>interleaved IQ, number of complex samples, output rate</returns>
    public (float[] iq, int n, double rate) Process(byte[] data, int offset, int n, double fs, double inCenterHz, double vfoHz, double want)
    {
        if (Math.Abs(fs - _fs) > 1 || Math.Abs(want - _want) > 1) { Design(fs, want); TuneHz = 0; }
        // follow the VFO, but only when it gets near the edge of the band (no constant retuning)
        if (TuneHz <= 0 || (vfoHz > 0 && Math.Abs(vfoHz - TuneHz) > 0.3 * OutRate))
            TuneHz = vfoHz > 0 ? Math.Round(vfoHz / 1000) * 1000 : inCenterHz;
        double off = TuneHz - inCenterHz;
        if (Math.Abs(off) > fs / 2) off = 0;              // VFO outside the stream: keep the stream centre
        double step = -2 * Math.PI * off / fs;
        float sc = (float)Math.Cos(step), ss = (float)Math.Sin(step);
        float rc = (float)_rc, rs = (float)_rs;
        int nt = _taps.Length;
        var outIq = new float[(n / _d + 2) * 2];
        int o = 0;
        for (int k = 0; k < n; k++)
        {
            float i = BitConverter.ToInt16(data, offset + 4 * k) / 32768f;
            float q = BitConverter.ToInt16(data, offset + 4 * k + 2) / 32768f;
            float mi = i * rc - q * rs, mq = i * rs + q * rc;
            float nc = rc * sc - rs * ss; rs = rc * ss + rs * sc; rc = nc;
            // history twice, so the newest L samples are always contiguous
            _hi[_pos] = _hi[_pos + nt] = mi; _hq[_pos] = _hq[_pos + nt] = mq;
            _pos = (_pos + 1) % nt;
            if (++_phase < _d) continue;
            _phase = 0;
            float ai = 0, aq = 0;
            for (int t = 0; t < nt; t++) { float w = _taps[t]; ai += w * _hi[_pos + t]; aq += w * _hq[_pos + t]; }
            outIq[o++] = ai; outIq[o++] = aq;
        }
        double mag = Math.Sqrt((double)rc * rc + (double)rs * rs);
        _rc = rc / mag; _rs = rs / mag;
        if (o < outIq.Length) Array.Resize(ref outIq, o);
        return (outIq, o / 2, OutRate);
    }
}
