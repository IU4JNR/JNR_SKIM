using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Client for an external DX cluster (DXSpider, AR-Cluster, CC Cluster…): logs in with the callsign,
/// reads the "DX de" lines and raises <see cref="SpotReceived"/>. Reconnects by itself.
/// </summary>
public sealed class ClusterClient : IDisposable
{
    public sealed record ClusterSpot(string Spotter, double FreqHz, string Call, string Comment, DateTime Utc, string Raw);

    // DX de IK4XYZ:     14025.0  JA1ZZZ       CW 18 dB 25 WPM CQ             1512Z
    private static readonly Regex DxLine = new(
        @"^DX de\s+(?<sp>[A-Z0-9/#\-]+?)-?#?:?\s+(?<f>\d+(?:\.\d+)?)\s+(?<call>[A-Z0-9/]+)\s*(?<cm>.*?)\s*(?<t>\d{4})Z",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public event Action<ClusterSpot>? SpotReceived;
    public event Action<string>? StatusChanged;

    public string Host { get; private set; } = "";
    public int Port { get; private set; }
    public bool Connected { get; private set; }
    public enum LinkState { Off, Connecting, Online, Error }
    /// <summary>Off = not used, Connecting = connecting or logging in, Online = logged in, Error = last attempt failed (retrying).</summary>
    public LinkState State { get; private set; } = LinkState.Off;
    public bool LoggedIn { get; private set; }
    public DateTime LastSpotUtc { get; private set; }
    public DateTime LastDataUtc { get; private set; }
    public DateTime ConnectedSinceUtc { get; private set; }
    public string LastError { get; private set; } = "";
    public int SpotCount;

    private CancellationTokenSource? _cts;
    private TcpClient? _tcp;
    private string _login = "";
    private string[] _commands = Array.Empty<string>();

    public static ClusterSpot? ParseLine(string line)
    {
        var m = DxLine.Match(line.Trim());
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups["f"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double khz) || khz < 100) return null;
        string spotter = m.Groups["sp"].Value.TrimEnd(':', '-', '#').ToUpperInvariant();
        string t = m.Groups["t"].Value;
        var now = DateTime.UtcNow;
        var utc = new DateTime(now.Year, now.Month, now.Day, int.Parse(t[..2]) % 24, int.Parse(t[2..]) % 60, 0, DateTimeKind.Utc);
        if (utc > now.AddMinutes(5)) utc = utc.AddDays(-1);
        return new ClusterSpot(spotter, khz * 1000.0, m.Groups["call"].Value.ToUpperInvariant(), m.Groups["cm"].Value.Trim(), utc, line.TrimEnd());
    }

    public void Start(string host, int port, string login, string commands)
    {
        Stop();
        Host = host.Trim(); Port = port; _login = login.Trim().ToUpperInvariant();
        _commands = commands.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (Host.Length == 0 || _login.Length == 0) { LastError = L.T("host o nominativo mancante"); State = LinkState.Error; return; }
        State = LinkState.Connecting; LastError = "";
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => Loop(ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _tcp?.Close(); } catch { }
        _cts = null; _tcp = null;
        State = LinkState.Off; LoggedIn = false;
        if (Connected) { Connected = false; StatusChanged?.Invoke("off"); }
    }

    private async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (State != LinkState.Error) State = LinkState.Connecting;
                LoggedIn = false;
                using var tcp = new TcpClient { NoDelay = true };
                _tcp = tcp;
                using (var cto = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cto.CancelAfter(TimeSpan.FromSeconds(15));
                    await tcp.ConnectAsync(Host, Port, cto.Token).ConfigureAwait(false);
                }
                var ns = tcp.GetStream();
                var enc = Encoding.Latin1;
                Connected = true; ConnectedSinceUtc = DateTime.UtcNow; State = LinkState.Connecting;
                StatusChanged?.Invoke("on");
                bool loggedIn = false;
                var sb = new StringBuilder();
                var buf = new byte[4096];
                var lastData = DateTime.UtcNow;
                async Task Send(string s)
                {
                    var b = enc.GetBytes(s + "\r\n");
                    await ns.WriteAsync(b, ct).ConfigureAwait(false);
                }
                while (!ct.IsCancellationRequested)
                {
                    using var rto = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    rto.CancelAfter(TimeSpan.FromMinutes(loggedIn ? 10 : 1));
                    int n;
                    try { n = await ns.ReadAsync(buf, rto.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        if (!loggedIn) { await Send(_login); loggedIn = true; continue; }
                        throw new IOException(L.T("nessun dato dal cluster"));
                    }
                    if (n <= 0) throw new IOException(L.T("connessione chiusa dal cluster"));
                    LastDataUtc = DateTime.UtcNow;
                    if (loggedIn && !LoggedIn) { LoggedIn = true; State = LinkState.Online; LastError = ""; }
                    sb.Append(enc.GetString(buf, 0, n));
                    string all = sb.ToString();
                    // prompt without newline: "login:", "Please enter your call:"
                    if (!loggedIn)
                    {
                        string low = all.ToLowerInvariant();
                        if (low.Contains("login") || low.Contains("call") || low.Contains("callsign"))
                        {
                            await Send(_login);
                            loggedIn = true;
                            await Task.Delay(1500, ct).ConfigureAwait(false);
                            foreach (var c in _commands) { await Send(c); await Task.Delay(300, ct).ConfigureAwait(false); }
                        }
                    }
                    int nl;
                    while ((nl = all.IndexOf('\n')) >= 0)
                    {
                        string line = all[..nl].TrimEnd('\r', '\a', '\0');
                        all = all[(nl + 1)..];
                        var sp = ParseLine(line);
                        if (sp != null) { Interlocked.Increment(ref SpotCount); LastSpotUtc = DateTime.UtcNow; LoggedIn = true; State = LinkState.Online; SpotReceived?.Invoke(sp); }
                    }
                    sb.Clear(); sb.Append(all.Length > 4096 ? all[^4096..] : all);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                LastError = ex.Message;
                State = LinkState.Error;
            }
            catch { }
            LoggedIn = false;
            if (Connected) { Connected = false; StatusChanged?.Invoke("off"); }
            if (!ct.IsCancellationRequested && State != LinkState.Error) { State = LinkState.Error; if (LastError.Length == 0) LastError = L.T("connessione chiusa dal cluster"); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false); } catch { }
        }
    }

    public void Dispose() => Stop();
}
