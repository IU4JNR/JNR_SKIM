using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Minimal DX-cluster style telnet server: external loggers (Log4OM, N1MM, DXLog...) connect,
/// log in with their call and receive "DX de ..." spot lines.
/// </summary>
public sealed class TelnetServer : IDisposable
{
    /// <summary>Behave like CW Skimmer's telnet port, for the RBN Aggregator.</summary>
    public bool AggregatorMode { get; set; }
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly List<Client> _clients = new();
    private readonly object _lock = new();

    public int Port { get; private set; }
    public bool Running => _listener != null;
    public string LastError { get; private set; } = "";
    public int ClientCount { get { lock (_lock) return _clients.Count; } }

    private sealed class Client
    {
        public TcpClient Tcp = null!;
        public Channel<string> Out = Channel.CreateBounded<string>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });
        public volatile bool LoggedIn;
        public string Call = "";
    }

    public void Start(int port, bool allowRemote = true)
    {
        Stop();
        try
        {
            _listener = new TcpListener(allowRemote ? IPAddress.Any : IPAddress.Loopback, port);
            _listener.Start();
            Port = port;
            LastError = "";
            _cts = new CancellationTokenSource();
            _ = AcceptLoop(_listener, _cts.Token);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _listener = null;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        lock (_lock)
        {
            foreach (var c in _clients) { try { c.Tcp.Close(); } catch { } }
            _clients.Clear();
        }
    }

    public void Broadcast(string line)
    {
        if (!line.EndsWith("\r\n")) line += "\r\n";
        lock (_lock)
            foreach (var c in _clients)
                if (c.LoggedIn) c.Out.Writer.TryWrite(line);
    }

    /// <summary>Formats a spot the way DX clusters / RBN do (fixed columns).</summary>
    public static string FormatSpot(string spotter, double freqHz, string call, string comment, DateTime utc)
    {
        string head = "DX de " + spotter + ":";
        string freq = (freqHz / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
        int pad = Math.Max(1, 24 - head.Length - freq.Length);
        string c = comment.Length > 30 ? comment[..30] : comment.PadRight(30);
        return head + new string(' ', pad) + freq + "  " + call.PadRight(13) + c + " " + utc.ToString("HHmm", CultureInfo.InvariantCulture) + "Z";
    }

    private async Task AcceptLoop(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await l.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch { return; }
            var c = new Client { Tcp = tcp };
            tcp.NoDelay = true;
            lock (_lock) _clients.Add(c);
            _ = Serve(c, ct);
        }
    }

    private async Task Serve(Client c, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var stream = c.Tcp.GetStream();
            var writer = WriteLoop(c, stream, linked.Token);
            // RBN Aggregator mode: greet like CW Skimmer does
            string greet = AggregatorMode ? "Please enter your callsign: " : "JNR_SKM CW/RTTY Skimmer by IU4JNR - spot server\r\n\r\nlogin: ";
            await c.Out.Writer.WriteAsync(greet, ct).ConfigureAwait(false);

            // log in after the first line, or automatically after 5 s
            var readTask = ReadLine(stream, linked.Token);
            var first = await Task.WhenAny(readTask, Task.Delay(5000, linked.Token)).ConfigureAwait(false);
            string? call = first == readTask ? await readTask.ConfigureAwait(false) : "";
            if (call == null) return;
            c.Call = call.Trim().ToUpperInvariant();
            string who = c.Call.Length > 0 ? c.Call : "OM";
            await c.Out.Writer.WriteAsync($"\r\nHello {who}, welcome to JNR_SKM skimmer.\r\n{who} de JNR_SKM >\r\n", ct).ConfigureAwait(false);
            c.LoggedIn = true;

            if (first != readTask) readTask = ReadLine(stream, linked.Token);
            while (!linked.IsCancellationRequested)
            {
                string? line = await readTask.ConfigureAwait(false);
                if (line == null) break;
                string cmd = line.Trim().ToLowerInvariant();
                if (cmd is "bye" or "quit" or "exit" or "q") break;
                if (cmd.Length > 0) await c.Out.Writer.WriteAsync($"{who} de JNR_SKM >\r\n", ct).ConfigureAwait(false);
                readTask = ReadLine(stream, linked.Token);
            }
            linked.Cancel();
            try { await writer.ConfigureAwait(false); } catch { }
        }
        catch { }
        finally
        {
            lock (_lock) _clients.Remove(c);
            try { c.Tcp.Close(); } catch { }
        }
    }

    private static async Task WriteLoop(Client c, NetworkStream s, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string msg = await c.Out.Reader.ReadAsync(ct).ConfigureAwait(false);
            var b = Encoding.ASCII.GetBytes(msg);
            await s.WriteAsync(b, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Reads one line, skipping telnet IAC negotiation. Returns null when the connection closes.</summary>
    private static async Task<string?> ReadLine(NetworkStream s, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        int iac = 0;
        while (true)
        {
            int n = await s.ReadAsync(one, ct).ConfigureAwait(false);
            if (n == 0) return sb.Length > 0 ? sb.ToString() : null;
            byte b = one[0];
            if (iac > 0) { iac--; if (iac == 1 && b < 251) iac = 0; continue; }
            if (b == 255) { iac = 2; continue; }
            if (b == '\n') return sb.ToString();
            if (b == '\r' || b == 0) continue;
            if (b >= 32 && b < 127 && sb.Length < 200) sb.Append((char)b);
        }
    }

    public void Dispose() => Stop();
}
