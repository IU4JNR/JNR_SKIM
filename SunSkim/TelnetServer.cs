using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    /// <summary>Behave like CW Skimmer Server's telnet port, for the RBN Aggregator.</summary>
    public bool AggregatorMode { get; set; }
    /// <summary>Aggregator mode: operator callsign, locator and program version for the sign-in banner.</summary>
    public string OperatorCall { get; set; } = "";
    public string OperatorGrid { get; set; } = "";
    /// <summary>Aggregator mode: QTH shown in the banner (the operator's country).</summary>
    public string OperatorQth { get; set; } = "";
    public string SoftwareVersion { get; set; } = "";
    /// <summary>Program and version the Aggregator is told, in Skimmer Server's own spelling (it checks the version).</summary>
    public const string CompatibleAs = "Skimmer Server v.1.6.0.145";
    /// <summary>Aggregator mode: the segment being skimmed (Hz), for the SETT answer.</summary>
    public Func<(double lo, double hi)>? SkimmedRange { get; set; }
    private readonly LinkedList<string> _history = new();      // for sh/dx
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
        {
            _history.AddLast(line);
            while (_history.Count > 100) _history.RemoveFirst();
            foreach (var c in _clients)
                if (c.LoggedIn) c.Out.Writer.TryWrite(line);
        }
    }

    /// <summary>
    /// The comment of a skimmer spot as CW Skimmer / Skimmer Server write it and the RBN Aggregator reads it:
    /// SNR first, no mode ("  23 dB  25 WPM  CQ"). A line with the mode before the SNR is RBN's own layout and
    /// the Aggregator ignores it.
    /// </summary>
    public static string SkimmerComment(double snrDb, double speed, bool rtty, string kind) =>
        string.Format(CultureInfo.InvariantCulture, "{0,4:0} dB  {1,2:0} {2}  {3}", snrDb, speed, rtty ? "BPS" : "WPM", kind);

    /// <summary>Answer to SKIMMER/SETT (the Aggregator forwards nothing without it): "SETT: vlNormal 7000.0-7040.0".</summary>
    public string SettReply()
    {
        var r = SkimmedRange?.Invoke() ?? (0, 0);
        string seg = r.hi > r.lo && r.lo > 0
            ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}-{1:0.0}", r.lo / 1000.0, r.hi / 1000.0)
            : "";
        return ("SETT: vlNormal " + seg).TrimEnd();
    }

    private string Banner()
    {
        if (!AggregatorMode) return "JNR_SKM CW/RTTY Skimmer by IU4JNR - spot server\r\n\r\nlogin: ";
        // exactly Skimmer Server's greeting. The Aggregator recognises the skimmer from the first line and reads
        // the program and its version before "is operated by": Aggregator 6.x accepts only CW Skimmer 1.71+ and
        // Skimmer Server 1.3+, written as Skimmer Server writes it ("Skimmer Server v.1.6.0.145"). JNR_SKM goes
        // in the operator-name field, so the node still shows what is really running.
        // Skimmer Server writes the operator on two lines: "... is operated by <name>, <call>" and then
        // "in <qth> (<grid>)". The Aggregator takes the callsign as the last word of the first one and the grid
        // square from the brackets of the next one: on one line it read "(GRID)" as the callsign and no grid.
        string op = OperatorCall.Length > 0 ? OperatorCall : "NOCALL";
        string grid = OperatorGrid.Length > 0 ? OperatorGrid : "";
        string qth = OperatorQth.Length > 0 ? OperatorQth : (grid.Length > 0 ? grid : "Unknown");
        // no blank lines: the Aggregator reads the banner line by line and stops at an empty one
        return "Welcome to the Skimmer Server Telnet cluster port!\r\n" +
               $"{CompatibleAs} is operated by JNR_SKM, {op}\r\n" +
               $"in {qth} ({grid})\r\n" +
               "Please enter your callsign: ";
    }

    private string Prompt(string who) => AggregatorMode
        ? $"{who} de SKIMMER {DateTime.UtcNow:yyyy-MM-dd HH:mm}Z CwSkimmer >\r\n"
        : $"{who} de JNR_SKM >\r\n";

    /// <summary>Answers a command; null when the line is not a command (a callsign at the login prompt).</summary>
    private string? Command(string line, string who)
    {
        string cmd = line.Trim().ToUpperInvariant();
        if (cmd.Length == 0) return null;
        if (cmd is "SKIMMER/SETT" or "SETT" or "SET/SETT") return SettReply() + "\r\n" + Prompt(who);
        if (cmd.StartsWith("SH/DX") || cmd.StartsWith("SHOW/DX"))
        {
            int n = 10;
            var parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1 && int.TryParse(parts[1], out int k)) n = Math.Clamp(k, 1, 100);
            List<string> last;
            lock (_lock) last = _history.Reverse().Take(n).Reverse().ToList();
            return string.Concat(last) + Prompt(who);
        }
        if (cmd.StartsWith("SKIMMER/") || cmd.StartsWith("SET/") || cmd.StartsWith("SH/") || cmd.StartsWith("SHOW/")) return Prompt(who);
        return null;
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
            await c.Out.Writer.WriteAsync(Banner(), ct).ConfigureAwait(false);

            // log in with the first line that is not a command (commands are answered even at the
            // login prompt, as the Aggregator expects), or automatically after 5 s
            var readTask = ReadLine(stream, linked.Token);
            string who = "OM";
            var deadline = Task.Delay(5000, linked.Token);
            while (true)
            {
                var first = await Task.WhenAny(readTask, deadline).ConfigureAwait(false);
                if (first != readTask) break;
                string? l0 = await readTask.ConfigureAwait(false);
                if (l0 == null) return;
                readTask = ReadLine(stream, linked.Token);
                var ans = Command(l0, who);
                if (ans != null) { await c.Out.Writer.WriteAsync(ans, ct).ConfigureAwait(false); continue; }
                if (l0.Trim().Length == 0) continue;
                c.Call = l0.Trim().ToUpperInvariant();
                who = c.Call;
                break;
            }
            await c.Out.Writer.WriteAsync($"\r\nHello {who}, welcome to JNR_SKM skimmer.\r\n{Prompt(who)}", ct).ConfigureAwait(false);
            c.LoggedIn = true;

            while (!linked.IsCancellationRequested)
            {
                string? line = await readTask.ConfigureAwait(false);
                if (line == null) break;
                string cmd = line.Trim().ToLowerInvariant();
                if (cmd is "bye" or "quit" or "exit" or "q") break;
                if (cmd.Length > 0) await c.Out.Writer.WriteAsync(Command(line, who) ?? Prompt(who), ct).ConfigureAwait(false);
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
            // a line ends with LF, or with CR alone: the RBN Aggregator sends Enter as CR NUL (telnet NVT), no LF.
            // The LF of a CR LF pair then gives an empty line, which the callers skip.
            if (b == '\n' || b == '\r') return sb.ToString();
            if (b == 0) continue;
            if (b >= 32 && b < 127 && sb.Length < 200) sb.Append((char)b);
        }
    }

    public void Dispose() => Stop();
}
