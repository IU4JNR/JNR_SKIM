using System;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Minimal Expert Electronics TCI client (WebSocket). Text commands are "name:arg1,arg2;".
/// Binary frames carry IQ / audio streams with a 64-byte header.
/// </summary>
public sealed class TciClient : IDisposable
{
    public event Action<string, string[]>? CommandReceived;   // background thread
    public event Action<bool>? ConnectionChanged;             // background thread
    public event Action<float[], int, int, int>? IqReceived;  // (interleaved IQ, nComplex, sampleRate, receiver)

    public bool IsConnected { get; private set; }
    public string LastError { get; private set; } = "";
    public bool SwapIq { get; set; }

    private Channel<string> _out = Channel.CreateUnbounded<string>();
    private CancellationTokenSource? _cts;
    private Task? _task;

    public void Start(string host, int port)
    {
        Stop();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _task = Task.Run(() => RunAsync(host, port, token));
    }

    public void Stop()
    {
        if (_cts == null) return;
        try { _cts.Cancel(); } catch { }
        try { _task?.Wait(1500); } catch { }
        _cts.Dispose();
        _cts = null; _task = null;
    }

    /// <summary>Queue a command; ';' is appended if missing. Dropped when not connected.</summary>
    public void Send(string cmd)
    {
        if (!IsConnected) return;
        if (!cmd.EndsWith(';')) cmd += ";";
        _out.Writer.TryWrite(cmd);
    }

    /// <summary>Send pending commands, wait briefly so they reach the radio (used on exit).</summary>
    public void Flush(int ms = 400)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (IsConnected && _out.Reader.Count > 0 && sw.ElapsedMilliseconds < ms) Thread.Sleep(20);
        Thread.Sleep(50);
    }

    private async Task RunAsync(string host, int port, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                await ws.ConnectAsync(new Uri($"ws://{host}:{port}"), ct).ConfigureAwait(false);
                _out = Channel.CreateUnbounded<string>();
                IsConnected = true;
                LastError = "";
                ConnectionChanged?.Invoke(true);
                var sender = SendLoop(ws, linked.Token);
                await ReceiveLoop(ws, ct).ConfigureAwait(false);
                linked.Cancel();
                try { await sender.ConfigureAwait(false); } catch { }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { LastError = ex.Message; }
            finally
            {
                bool was = IsConnected;
                IsConnected = false;
                if (was) ConnectionChanged?.Invoke(false);
                if (ws.State == WebSocketState.Open)
                {
                    try
                    {
                        using var c = new CancellationTokenSource(500);
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", c.Token).ConfigureAwait(false);
                    }
                    catch { }
                }
            }
            try { await Task.Delay(3000, ct).ConfigureAwait(false); } catch { }
        }
    }

    private async Task SendLoop(ClientWebSocket ws, CancellationToken ct)
    {
        var reader = _out.Reader;
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            string msg = await reader.ReadAsync(ct).ConfigureAwait(false);
            var bytes = Encoding.ASCII.GetBytes(msg);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
    }

    private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[256 * 1024];
        var ms = new MemoryStream();
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            ms.SetLength(0);
            WebSocketReceiveResult r;
            do
            {
                r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) return;
                ms.Write(buffer, 0, r.Count);
            } while (!r.EndOfMessage);

            if (r.MessageType == WebSocketMessageType.Text)
                HandleText(Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length));
            else
                HandleBinary(ms.GetBuffer(), (int)ms.Length);
        }
    }

    private void HandleText(string text)
    {
        foreach (var part in text.Split(';'))
        {
            var cmd = part.Trim();
            if (cmd.Length == 0) continue;
            int colon = cmd.IndexOf(':');
            string name = (colon < 0 ? cmd : cmd[..colon]).Trim().ToLowerInvariant();
            string[] args = colon < 0 ? Array.Empty<string>() : cmd[(colon + 1)..].Split(',');
            for (int i = 0; i < args.Length; i++) args[i] = args[i].Trim();
            try { CommandReceived?.Invoke(name, args); } catch { }
        }
    }

    private void HandleBinary(byte[] b, int len)
    {
        const int header = 64;
        if (len <= header) return;
        int rx = BitConverter.ToInt32(b, 0);
        int sr = BitConverter.ToInt32(b, 4);
        int fmt = BitConverter.ToInt32(b, 8);
        int type = BitConverter.ToInt32(b, 24);
        if (type != 0 || sr <= 0) return; // only IQ
        int payload = len - header;
        float[] data;
        switch (fmt)
        {
            case 3: // float32
                data = new float[payload / 4];
                Buffer.BlockCopy(b, header, data, 0, data.Length * 4);
                break;
            case 2: // int32
                data = new float[payload / 4];
                for (int i = 0; i < data.Length; i++) data[i] = BitConverter.ToInt32(b, header + 4 * i) / 2147483648f;
                break;
            case 1: // int24
                data = new float[payload / 3];
                for (int i = 0; i < data.Length; i++)
                {
                    int o = header + 3 * i;
                    int v = (b[o] | (b[o + 1] << 8) | (b[o + 2] << 16)) << 8 >> 8;
                    data[i] = v / 8388608f;
                }
                break;
            default: // int16
                data = new float[payload / 2];
                for (int i = 0; i < data.Length; i++) data[i] = BitConverter.ToInt16(b, header + 2 * i) / 32768f;
                break;
        }
        int n = data.Length / 2;
        if (SwapIq)
            for (int i = 0; i < n; i++) (data[2 * i], data[2 * i + 1]) = (data[2 * i + 1], data[2 * i]);
        IqReceived?.Invoke(data, n, sr, rx);
    }

    public static double ParseD(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    public static int ParseI(string s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    public static bool ParseB(string s) => s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1";

    public void Dispose() => Stop();
}
