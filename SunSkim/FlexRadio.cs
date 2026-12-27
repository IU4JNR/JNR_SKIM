using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// FlexRadio SmartSDR client: TCP API (port 4992) for status/commands and a DAX IQ stream
/// received as VITA-49 packets over UDP. The DAX IQ channel must be assigned to a panadapter in SmartSDR.
/// </summary>
public sealed class FlexRadio : IRadioSource
{
    private readonly Func<AppSettings> _s;
    private CancellationTokenSource? _cts;
    private Task? _task;
    private TcpClient? _tcp;
    private UdpClient? _udp;
    private readonly object _sendLock = new();
    private int _seq;
    private readonly Dictionary<int, Action<int, string>> _pending = new();
    private readonly object _stateLock = new();

    private string _handle = "";
    private string _version = "";
    private string _guiClientId = "";
    private uint _streamId;
    private volatile bool _iq;
    private DateTime _lastIq = DateTime.MinValue;
    private IPAddress? _radioIp;

    private sealed class Pan { public double CenterMHz; public int DaxIq; }
    private sealed class Slice { public int Id; public double FreqMHz; public bool Tx, Active, InUse = true; public string Pan = ""; public string Letter = ""; }
    private readonly Dictionary<string, Pan> _pans = new();
    private readonly Dictionary<int, Slice> _slices = new();
    private readonly Dictionary<string, int> _spotIdx = new();

    // diagnostics
    private long _udpPackets, _udpIq, _udpOtherStream, _lostPackets;
    public long LostPackets => _lostPackets;
    private int _lastCount = -1, _lastPerPacket;
    private int _lastClass;
    private int _endian;            // 0 = unknown, 1 = big-endian, 2 = little-endian
    private int _endianVotesBE, _endianVotesLE;
    private string _streamError = "";
    private StreamWriter? _log;
    private int _logLines;

    public IqLevelMeter IqLevel { get; } = new();

    public string Diagnostics =>
        $"UDP: {_udpPackets} {L.T("pacchetti")}, {_udpIq} DAX IQ, {_lostPackets} {L.T("persi")}" +
        (_udpOtherStream > 0 ? $", {_udpOtherStream} {L.T("di altri stream")}" : "") +
        (_lastClass != 0 ? $", {L.T("classe")} 0x{_lastClass:X4}" : "") +
        (_endian == 1 ? ", BE" : _endian == 2 ? ", LE" : "") +
        (_streamId != 0 ? $", stream 0x{_streamId:X8}" : ", " + L.T("stream non creato")) +
        (_streamError.Length > 0 ? "\n" + _streamError : "");

    public static string LogPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JNR_SKM", $"smartsdr{AppSettings.SessionSuffix}.log");

    private void Log(string dir, string line)
    {
        try
        {
            if (_log == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                _log = new StreamWriter(LogPath, false, Encoding.ASCII) { AutoFlush = true };
            }
            if (_logLines++ > 5000) return;
            _log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {dir} {line}");
        }
        catch { }
    }

    // IQ batching
    private readonly float[] _batch = new float[2 * 2048];
    private int _batchN, _batchRate;

    public FlexRadio(Func<AppSettings> settings) { _s = settings; }

    public string Kind => "Flex";
    public bool IsConnected { get; private set; }
    public bool IqRunning => _iq && (DateTime.UtcNow - _lastIq).TotalSeconds < 2;
    public string LastError { get; private set; } = "";
    public string DeviceName { get; private set; } = "";
    public string Endpoint { get; private set; } = "";
    public double DdsHz { get; private set; }
    public double VfoAHz { get; private set; }
    public double VfoBHz { get; private set; }
    public bool Split { get; private set; }

    public event Action<bool>? ConnectionChanged;
    public event Action<float[], int, int>? IqReceived;

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _task = Task.Run(() => RunAsync(ct));
    }

    public void Stop()
    {
        if (_cts == null) return;
        if (IsConnected)
        {
            foreach (var idx in _spotIdx.Values.ToList()) Command($"spot remove {idx}");
            if (_streamId != 0) Command($"stream remove 0x{_streamId:X8}");
            Thread.Sleep(200);
        }
        try { _cts.Cancel(); } catch { }
        try { _tcp?.Close(); } catch { }
        try { _udp?.Close(); } catch { }
        try { _task?.Wait(1500); } catch { }
        _cts.Dispose(); _cts = null; _task = null;
        try { _log?.Dispose(); } catch { }
        _log = null;
    }

    public void Flush() => Thread.Sleep(150);

    // ------------------------------------------------------------------ connection

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var s = _s();
            try
            {
                string host = s.FlexHost.Trim();
                if (host.Length == 0 || host.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    LastError = L.T("Ricerca radio FlexRadio in rete…");
                    host = await DiscoverAsync(s.FlexDiscoveryPort, TimeSpan.FromSeconds(4), ct).ConfigureAwait(false) ?? "";
                    if (host.Length == 0) { LastError = L.T("Nessuna radio FlexRadio trovata (indicare l'indirizzo IP)"); throw new IOException(LastError); }
                }
                Endpoint = $"{host}:{s.FlexPort}";
                ResetState();
                _tcp = new TcpClient { NoDelay = true };
                await _tcp.ConnectAsync(host, s.FlexPort, ct).ConfigureAwait(false);
                _radioIp = ((IPEndPoint)_tcp.Client.RemoteEndPoint!).Address;
                _udp = new UdpClient(new IPEndPoint(IPAddress.Any, s.FlexUdpPort));
                try { _udp.Client.ReceiveBufferSize = 8 * 1024 * 1024; } catch { }
                _ = UdpLoop(_udp, ct);
                IsConnected = true;
                LastError = "";
                ConnectionChanged?.Invoke(true);

                using var reader = new StreamReader(_tcp.GetStream(), Encoding.ASCII);
                var setup = Task.Run(() => SetupAsync(ct), ct);
                while (!ct.IsCancellationRequested)
                {
                    string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line == null) break;
                    HandleLine(line);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (LastError != L.T("Nessuna radio FlexRadio trovata (indicare l'indirizzo IP)")) LastError = ex.Message; }
            finally
            {
                bool was = IsConnected;
                IsConnected = false; _iq = false;
                try { _tcp?.Close(); } catch { }
                try { _udp?.Close(); } catch { }
                if (was) ConnectionChanged?.Invoke(false);
            }
            try { await Task.Delay(3000, ct).ConfigureAwait(false); } catch { }
        }
    }

    private void ResetState()
    {
        lock (_stateLock)
        {
            _handle = ""; _version = ""; _guiClientId = ""; _streamId = 0;
            _udpPackets = _udpIq = _udpOtherStream = _lostPackets = 0; _lastCount = -1; _lastClass = 0; _endian = 0; _endianVotesBE = _endianVotesLE = 0;
            _streamError = "";
            _pans.Clear(); _slices.Clear(); _spotIdx.Clear(); _pending.Clear();
            DdsHz = 0; VfoAHz = 0; VfoBHz = 0; Split = false;
        }
    }

    private async Task SetupAsync(CancellationToken ct)
    {
        var s = _s();
        for (int i = 0; i < 50 && _handle.Length == 0 && !ct.IsCancellationRequested; i++) await Task.Delay(100, ct);
        Log("--", $"versione {_version} handle {_handle} radio {_radioIp}");
        Command("client program JNR_SKM");
        Command("sub client all");
        Command("sub slice all");
        Command("sub pan all");
        Command("sub tx all");
        Command("sub daxiq all");
        Command("sub radio all");
        int localPort = ((IPEndPoint)_udp!.Client.LocalEndPoint!).Port;
        Log("--", $"porta UDP locale {localPort}");
        Command($"client udpport {localPort}");                 // SmartSDR v1/v2/v3.x
        for (int i = 0; i < 5; i++)                              // SmartSDR v3+: register over UDP
        {
            SendUdpRegister();
            await Task.Delay(200, ct);
        }
        // bind to the SmartSDR GUI client (multiFLEX) so we see its slices/panadapters
        for (int i = 0; i < 20 && _guiClientId.Length == 0 && !ct.IsCancellationRequested; i++) await Task.Delay(100, ct);
        if (_guiClientId.Length > 0) Command($"client bind client_id={_guiClientId}");
        await Task.Delay(500, ct);

        int ch = Math.Clamp(s.FlexDaxIqChannel, 1, 4);
        // make sure a panadapter carries the DAX IQ channel (the stream is silent otherwise)
        string pan;
        lock (_stateLock)
        {
            pan = _pans.FirstOrDefault(p => p.Value.DaxIq == ch).Key ?? "";
            if (pan.Length == 0)
            {
                // only a panadapter with no DAX IQ channel: taking one that carries another channel would cut off
                // whoever uses it (e.g. another JNR_SKM session on DAX IQ 1)
                var sl = _slices.Values.FirstOrDefault(x => x.Active) ?? _slices.Values.FirstOrDefault();
                bool Free(string k) => k.Length > 0 && _pans.TryGetValue(k, out var pp) && pp.DaxIq == 0;
                pan = sl != null && Free(sl.Pan) ? sl.Pan
                    : _slices.Values.Select(x => x.Pan).FirstOrDefault(Free) ?? _pans.FirstOrDefault(p => p.Value.DaxIq == 0).Key ?? "";
                if (pan.Length == 0)
                    _streamError = L.F("Tutti i panadapter usano già un altro canale DAX IQ: assegnare DAX IQ {0} a un panadapter in SmartSDR.", ch);
            }
        }
        if (pan.Length > 0 && !_pans.Any(p => p.Value.DaxIq == ch))
        {
            Log("--", $"assegno DAX IQ {ch} al panadapter {pan}");
            Command($"display pan set {pan} daxiq_channel={ch}");
            await Task.Delay(300, ct);
        }

        Command($"stream create type=dax_iq daxiq_channel={ch}", (code, msg) =>
        {
            if (code == 0 && TryHex(msg, out uint id) && id != 0) StreamCreated(id);
            else
            {
                _streamError = $"stream create type=dax_iq: {L.T("errore")} 0x{code:X8} {msg}";
                Command($"stream create daxiq={ch} port={localPort}", (c2, m2) =>         // SmartSDR v2 syntax
                {
                    if (c2 == 0 && TryHex(m2, out uint id2) && id2 != 0) { _streamError = ""; StreamCreated(id2); }
                    else _streamError += $"\nstream create daxiq={ch}: {L.T("errore")} 0x{c2:X8} {m2}. " + L.F("Assegnare DAX IQ {0} a un panadapter in SmartSDR.", ch);
                });
            }
        });

        // keep registering the UDP port until IQ flows (v3 radios ignore 'client udpport')
        for (int i = 0; i < 20 && !ct.IsCancellationRequested && _udpIq == 0; i++)
        {
            await Task.Delay(1000, ct);
            if (_udpIq == 0) SendUdpRegister();
        }
        if (_udpPackets == 0)
            _streamError += (_streamError.Length > 0 ? "\n" : "") +
                L.T("Nessun pacchetto UDP ricevuto: consentire JNR_SKM nel firewall di Windows (reti private).");
    }

    private void StreamCreated(uint id)
    {
        _streamId = id;
        var rate = _s().IqSampleRate;
        Log("--", $"stream DAX IQ 0x{id:X8}");
        Command($"stream set 0x{id:X8} daxiq_rate={rate}");
    }

    private void SendUdpRegister()
    {
        if (_udp == null || _radioIp == null || _handle.Length == 0) return;
        var b = Encoding.ASCII.GetBytes($"client udp_register handle=0x{_handle}");
        foreach (int port in new[] { 4991, 4993 })
            try { _udp.Send(b, b.Length, new IPEndPoint(_radioIp, port)); } catch { }
    }

    private static bool TryHex(string s, out uint v)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
    }

    private void Command(string cmd, Action<int, string>? reply = null)
    {
        var tcp = _tcp;
        if (tcp == null || !tcp.Connected) return;
        lock (_sendLock)
        {
            int seq = ++_seq;
            if (reply != null) lock (_pending) _pending[seq] = reply;
            Log(">>", $"C{seq}|{cmd}");
            var b = Encoding.ASCII.GetBytes($"C{seq}|{cmd}\n");
            try { tcp.GetStream().Write(b, 0, b.Length); } catch (Exception ex) { LastError = ex.Message; }
        }
    }

    // ------------------------------------------------------------------ TCP messages

    internal void HandleLine(string line)
    {
        if (line.Length < 2) return;
        if (line[0] != 'S' || line.Contains("|slice") || line.Contains("|display pan") || line.Contains("|stream") ||
            line.Contains("|client") || line.Contains("daxiq"))
            Log("<<", line);
        switch (line[0])
        {
            case 'V': _version = line[1..]; break;
            case 'H': _handle = line[1..].Trim(); break;
            case 'R':
            {
                var p = line[1..].Split('|');
                if (p.Length >= 2 && int.TryParse(p[0], out int seq))
                {
                    TryHex(p[1], out uint code);
                    Action<int, string>? cb;
                    lock (_pending) { _pending.TryGetValue(seq, out cb); _pending.Remove(seq); }
                    cb?.Invoke((int)code, p.Length >= 3 ? p[2] : "");
                }
                break;
            }
            case 'S':
            {
                int bar = line.IndexOf('|');
                if (bar > 0) HandleStatus(line[(bar + 1)..]);
                break;
            }
        }
    }

    private static Dictionary<string, string> KeyValues(IEnumerable<string> tokens)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tokens)
        {
            int eq = t.IndexOf('=');
            if (eq > 0) d[t[..eq]] = t[(eq + 1)..];
            else d[t] = "";
        }
        return d;
    }

    private static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private void HandleStatus(string status)
    {
        var tok = status.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length < 2) return;
        lock (_stateLock)
        {
            switch (tok[0])
            {
                case "slice":
                {
                    if (!int.TryParse(tok[1], out int id)) return;
                    var kv = KeyValues(tok.Skip(2));
                    if (!_slices.TryGetValue(id, out var sl)) _slices[id] = sl = new Slice { Id = id };
                    if (kv.TryGetValue("in_use", out var iu)) sl.InUse = iu == "1";
                    if (kv.TryGetValue("RF_frequency", out var f)) sl.FreqMHz = D(f);
                    if (kv.TryGetValue("index_letter", out var lt)) sl.Letter = lt;
                    if (kv.TryGetValue("tx", out var tx)) sl.Tx = tx == "1";
                    if (kv.TryGetValue("active", out var ac)) sl.Active = ac == "1";
                    if (kv.TryGetValue("pan", out var pan)) sl.Pan = pan;
                    if (!sl.InUse) _slices.Remove(id);
                    break;
                }
                case "display" when tok.Length >= 3 && tok[1] == "pan":
                {
                    string id = tok[2];
                    var kv = KeyValues(tok.Skip(3));
                    if (kv.ContainsKey("removed")) { _pans.Remove(id); break; }
                    if (!_pans.TryGetValue(id, out var p)) _pans[id] = p = new Pan();
                    if (kv.TryGetValue("center", out var c)) p.CenterMHz = D(c);
                    if (kv.TryGetValue("daxiq_channel", out var dx) || kv.TryGetValue("daxiq", out dx)) p.DaxIq = (int)D(dx);
                    break;
                }
                case "client" when tok.Length >= 3 && tok[2] == "connected":
                {
                    var kv = KeyValues(tok.Skip(3));
                    if (kv.TryGetValue("client_id", out var cid) && cid.Length > 0 &&
                        kv.TryGetValue("program", out var prog) && !prog.StartsWith("SunSkim", StringComparison.OrdinalIgnoreCase) && !prog.StartsWith("JNR_SKM", StringComparison.OrdinalIgnoreCase) &&
                        _guiClientId.Length == 0)
                        _guiClientId = cid;
                    break;
                }
                case "stream" when tok.Length >= 3:
                {
                    var kv = KeyValues(tok.Skip(2));
                    if (kv.TryGetValue("type", out var ty) && ty == "dax_iq" && kv.TryGetValue("payload_endian", out var pe) &&
                        (_streamId == 0 || (TryHex(tok[1], out uint sid) && sid == _streamId)))
                    {
                        int e = pe.Equals("little", StringComparison.OrdinalIgnoreCase) ? 2 : pe.Equals("big", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                        if (e != 0 && e != _endian) { _endian = e; Log("--", $"payload_endian={pe} dichiarato dalla radio"); }
                    }
                    break;
                }
                case "radio":
                {
                    var kv = KeyValues(tok.Skip(1));
                    if (kv.TryGetValue("nickname", out var nn)) DeviceName = nn.Replace('\u007f', ' ');
                    break;
                }
            }
            UpdateDerived();
        }
    }

    private void UpdateDerived()
    {
        int ch = Math.Clamp(_s().FlexDaxIqChannel, 1, 4);
        var panKv = _pans.FirstOrDefault(p => p.Value.DaxIq == ch);
        if (panKv.Value == null && _pans.Count == 1) panKv = _pans.First();
        string panId = panKv.Key ?? "";
        if (panKv.Value != null) DdsHz = panKv.Value.CenterMHz * 1e6;

        // slices on the decoded panadapter, in SmartSDR order (A, B, C ...)
        var onPan = _slices.Values.Where(sl => panId.Length == 0 || sl.Pan.Length == 0 || sl.Pan == panId)
            .OrderBy(sl => sl.Letter.Length == 0 ? "~" : sl.Letter).ThenBy(sl => sl.Id).ToList();
        if (onPan.Count == 0) { _sliceList = Array.Empty<RadioSlice>(); return; }
        var sl2 = new RadioSlice[onPan.Count];
        for (int i = 0; i < sl2.Length; i++)
            sl2[i] = new RadioSlice(onPan[i].Letter.Length > 0 ? onPan[i].Letter : ((char)('A' + i)).ToString(), onPan[i].FreqMHz * 1e6, onPan[i].Tx);
        _sliceList = sl2;
        var tx = _slices.Values.FirstOrDefault(sl => sl.Tx);
        var first = onPan[0];
        // SmartSDR split = the SPLIT button adds a slice (B...) on the same panadapter and moves TX onto it:
        // VFO A = first slice (RX, the DX), VFO B = TX slice.
        bool split = tx != null && tx.Id != first.Id && onPan.Contains(tx) && onPan.Count >= 2;
        Slice rx = split ? first : (onPan.FirstOrDefault(sl => sl.Active) ?? first);
        if (split != Split)
            Log("--", split ? $"SPLIT ON: RX slice {first.Letter}{first.Id} {first.FreqMHz:F6}, TX slice {tx!.Letter}{tx.Id} {tx.FreqMHz:F6}"
                            : $"SPLIT OFF: RX slice {rx.Letter}{rx.Id} {rx.FreqMHz:F6}");
        Split = split;
        VfoAHz = rx.FreqMHz * 1e6;
        VfoBHz = split ? tx!.FreqMHz * 1e6 : VfoAHz;
        _rxSlice = rx.Id; _txSlice = split ? tx!.Id : rx.Id;
    }
    private int _rxSlice = -1, _txSlice = -1;
    private volatile RadioSlice[] _sliceList = Array.Empty<RadioSlice>();
    public System.Collections.Generic.IReadOnlyList<RadioSlice> Slices => _sliceList;

    // ------------------------------------------------------------------ UDP / VITA-49

    private async Task UdpLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(ct).ConfigureAwait(false); }
            catch { return; }
            try { HandleVita(r.Buffer); } catch { }
        }
    }

    /// <summary>
    /// Parses a VITA-49 IF data packet carrying DAX IQ (class 0x02E3..0x02E6, float32 I/Q).
    /// The header is big-endian; the payload byte order is detected automatically.
    /// </summary>
    internal void HandleVita(byte[] b)
    {
        _udpPackets++;
        if (b.Length < 28) return;
        uint w0 = BE32(b, 0);
        int type = (int)(w0 >> 28);
        if (type != 1 && type != 3) return;                     // IF / extension data with stream id
        bool hasClass = (w0 & 0x08000000) != 0;
        bool trailer = (w0 & 0x04000000) != 0;
        int tsi = (int)((w0 >> 22) & 3), tsf = (int)((w0 >> 20) & 3);
        int words = (int)(w0 & 0xFFFF);
        int off = 4;
        uint stream = BE32(b, off); off += 4;
        int classCode = 0;
        if (hasClass) { classCode = (int)(BE32(b, off + 4) & 0xFFFF); off += 8; }
        if (tsi != 0) off += 4;
        if (tsf != 0) off += 8;
        int end = Math.Min(b.Length, words > 0 ? words * 4 : b.Length) - (trailer ? 4 : 0);
        int rate = classCode switch { 0x02E3 => 24000, 0x02E4 => 48000, 0x02E5 => 96000, 0x02E6 => 192000, _ => 0 };
        if (rate == 0) return;
        _lastClass = classCode;
        if (_streamId != 0 && stream != _streamId)
        {
            // another DAX IQ stream: accept it only if ours never shows up
            _udpOtherStream++;
            if (_udpIq > 0 || _udpOtherStream < 50) return;
        }
        _udpIq++;
        int nFloats = (end - off) / 4;
        if (nFloats < 2) return;

        if (_endian == 0)
        {
            int score = PlausibleFloats(b, off, nFloats, true) - PlausibleFloats(b, off, nFloats, false);
            if (score > 0) _endianVotesBE++; else if (score < 0) _endianVotesLE++;
            if (_endianVotesBE >= 5 || _endianVotesLE >= 5)
            {
                _endian = _endianVotesBE >= _endianVotesLE ? 1 : 2;
                Log("--", $"payload {(_endian == 1 ? "big" : "little")}-endian, classe 0x{classCode:X4}, {nFloats / 2} campioni/pacchetto");
            }
        }
        if (_endian == 0) return;           // wait until the byte order is known
        bool be = _endian == 1;
        bool swap = _s().SwapIq;

        // lost packets (4-bit VITA counter): fill the gap with silence so CW timing is preserved
        int count = (int)((w0 >> 16) & 0xF);
        int per = nFloats / 2;
        if (_lastCount >= 0)
        {
            int missing = (count - _lastCount - 1) & 0xF;
            if (missing > 0 && missing < 12)
            {
                _lostPackets += missing;
                int fill = Math.Min(missing * Math.Max(per, _lastPerPacket), 8 * per);
                for (int k = 0; k < fill; k++) PushSample(0, 0, rate);
            }
        }
        _lastCount = count; _lastPerPacket = per;
        for (int i = 0; i + 1 < nFloats; i += 2)
        {
            float a = be ? BEf(b, off + 4 * i) : BitConverter.ToSingle(b, off + 4 * i);
            float q = be ? BEf(b, off + 4 * i + 4) : BitConverter.ToSingle(b, off + 4 * i + 4);
            if (!float.IsFinite(a) || !float.IsFinite(q) || Math.Abs(a) > 1e9f || Math.Abs(q) > 1e9f) { a = 0; q = 0; }
            PushSample(swap ? q : a, swap ? a : q, rate);
        }
    }

    private void PushSample(float i, float q, int rate)
    {
        if (_batchRate != rate) { _batchN = 0; _batchRate = rate; }
        _batch[2 * _batchN] = i;
        _batch[2 * _batchN + 1] = q;
        if (++_batchN == _batch.Length / 2)
        {
            var copy = new float[_batch.Length];
            Array.Copy(_batch, copy, copy.Length);
            IqLevel.Update(copy, rate);
            _batchN = 0;
            _iq = true; _lastIq = DateTime.UtcNow;
            IqReceived?.Invoke(copy, copy.Length / 2, rate);
        }
    }

    /// <summary>Counts samples that look like sane IQ values (finite, |v| below 1e4, not denormal garbage).</summary>
    private static int PlausibleFloats(byte[] b, int off, int n, bool bigEndian)
    {
        int ok = 0, m = Math.Min(n, 64);
        for (int i = 0; i < m; i++)
        {
            float v = bigEndian ? BEf(b, off + 4 * i) : BitConverter.ToSingle(b, off + 4 * i);
            float av = Math.Abs(v);
            if (float.IsFinite(v) && (av == 0 || (av > 1e-15f && av < 1e9f))) ok++;
        }
        return ok;
    }

    private static uint BE32(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
    private static float BEf(byte[] b, int o) => BitConverter.Int32BitsToSingle((int)BE32(b, o));

    /// <summary>Listens for SmartSDR discovery broadcasts and returns the first radio's IP.</summary>
    public static async Task<string?> DiscoverAsync(int port, TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            using var u = new UdpClient();
            u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            u.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            while (!cts.IsCancellationRequested)
            {
                var r = await u.ReceiveAsync(cts.Token).ConfigureAwait(false);
                string text = Encoding.ASCII.GetString(r.Buffer).Replace('\0', ' ');
                int i = text.IndexOf(" ip=", StringComparison.Ordinal);
                if (i < 0) i = text.IndexOf("ip=", StringComparison.Ordinal) - 1;
                if (i >= -1)
                {
                    string rest = text[(i + 4)..];
                    string ip = new string(rest.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
                    if (IPAddress.TryParse(ip, out _)) return ip;
                }
                return r.RemoteEndPoint.Address.ToString();
            }
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------------ spots / tuning

    private static string Enc(string s) => s.Replace(' ', '\u007f');

    public void SendSpot(string label, double freqHz, string mode, int argb, string text)
    {
        DeleteSpot(label);
        // with the silence rule JNR_SKM removes the spot itself: the radio must not drop it first
        int life = Math.Max(1, _s().SpotLifetimeMin) * 60;
        if (_s().EffectiveSilenceSec > 0) life = Math.Max(life, 7200);
        string cmd = string.Format(CultureInfo.InvariantCulture,
            "spot add rx_freq={0:F6} callsign={1} mode={2} color=#{3:X8} source=JNR_SKM spotter_callsign={6} timestamp={7} lifetime_seconds={4} comment={5}",
            freqHz / 1e6, Enc(label), mode.ToUpperInvariant(), unchecked((uint)argb), life, Enc(text),
            Enc(string.IsNullOrWhiteSpace(_s().TelnetSpotter) ? "JNRSKM" : _s().TelnetSpotter.Trim().ToUpperInvariant()),
            DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Command(cmd, (code, msg) =>
        {
            if (code == 0 && int.TryParse(msg.Trim(), out int idx)) lock (_spotIdx) _spotIdx[label] = idx;
        });
    }

    public void DeleteSpot(string label)
    {
        int idx;
        lock (_spotIdx)
        {
            if (!_spotIdx.TryGetValue(label, out idx)) return;
            _spotIdx.Remove(label);
        }
        Command($"spot remove {idx}");
    }

    public void Tune(int vfo, double freqHz)
    {
        int slice = vfo == 1 ? _txSlice : _rxSlice;
        if (slice < 0) return;
        Command(string.Format(CultureInfo.InvariantCulture, "slice tune {0} {1:F6}", slice, freqHz / 1e6));
        // the radio does not always echo our own tune back: move the VFO line at once
        if (_slices.TryGetValue(slice, out var sl)) sl.FreqMHz = freqHz / 1e6;
        if (vfo == 1 && Split) VfoBHz = freqHz;
        else { VfoAHz = freqHz; if (!Split) VfoBHz = freqHz; }
    }

    public void Dispose() => Stop();
}
