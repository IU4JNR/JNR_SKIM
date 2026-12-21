using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SunSkim.Dsp;

// Synthetic-signal test for the SunSkim DSP engine.
// Exit code 0 = all checks passed.

const int Fs = 48000;
const double Dds = 14_020_000, VfoA = 14_025_000;
var rnd = new Random(1234);

var morse = new Dictionary<char, string>
{
    ['A'] = ".-", ['B'] = "-...", ['C'] = "-.-.", ['D'] = "-..", ['E'] = ".", ['F'] = "..-.", ['G'] = "--.",
    ['H'] = "....", ['I'] = "..", ['J'] = ".---", ['K'] = "-.-", ['L'] = ".-..", ['M'] = "--", ['N'] = "-.",
    ['O'] = "---", ['P'] = ".--.", ['Q'] = "--.-", ['R'] = ".-.", ['S'] = "...", ['T'] = "-", ['U'] = "..-",
    ['V'] = "...-", ['W'] = ".--", ['X'] = "-..-", ['Y'] = "-.--", ['Z'] = "--..", ['0'] = "-----",
    ['1'] = ".----", ['2'] = "..---", ['3'] = "...--", ['4'] = "....-", ['5'] = ".....", ['6'] = "-....",
    ['7'] = "--...", ['8'] = "---..", ['9'] = "----.", ['/'] = "-..-."
};

// keying envelope (0..1) for a CW text
float[] CwEnvelope(string text, double wpm, double seconds, double startSec, double stopSec = 1e9)
{
    int total = (int)(seconds * Fs);
    var env = new float[total];
    double dit = 1.2 / wpm;
    var segs = new List<(double t0, double t1)>();
    double t = startSec;
    while (t < Math.Min(seconds, stopSec))
    {
        foreach (char ch in text)
        {
            if (ch == ' ') { t += 4 * dit; continue; }
            foreach (char e in morse[ch])
            {
                double len = e == '.' ? dit : 3 * dit;
                segs.Add((t, t + len));
                t += len + dit;
            }
            t += 2 * dit;
        }
    }
    double rise = 0.004;
    foreach (var (t0, t1) in segs)
    {
        int a = (int)(t0 * Fs), b = Math.Min(total, (int)((t1 + rise) * Fs));
        for (int i = Math.Max(0, a); i < b; i++)
        {
            double tt = (double)i / Fs;
            double v = 1;
            if (tt - t0 < rise) v = 0.5 - 0.5 * Math.Cos(Math.PI * (tt - t0) / rise);
            if (tt > t1) v = 0.5 + 0.5 * Math.Cos(Math.PI * (tt - t1) / rise);
            env[i] = (float)Math.Max(env[i], v);
        }
    }
    return env;
}

string Ltrs = "\0E\nA SIU\rDRJNFCKTZLWHYPQOBG\u000fMXV\u000e";
string Figs = "\03\n- \a87\r$4',!:(5\")2#6019?&\u000f./;\u000e";
// RTTY bit stream: returns +1 for mark, -1 for space per sample
sbyte[] RttyBits(string text, double seconds)
{
    int total = (int)(seconds * Fs);
    var bits = new sbyte[total];
    double spb = Fs / 45.45;
    double t = 0.3 * Fs;
    for (int i = 0; i < Math.Min(total, (int)t); i++) bits[i] = 1;
    while (t < total)
    {
        var codes = new List<int>();
        bool figs = false;
        foreach (char ch in text)
        {
            int l = Ltrs.IndexOf(ch);
            if (ch == ' ') { codes.Add(4); figs = false; continue; }
            if (l > 0) { if (figs) { codes.Add(0x1f); figs = false; } codes.Add(l); }
            else { if (!figs) { codes.Add(0x1b); figs = true; } codes.Add(Figs.IndexOf(ch)); }
        }
        foreach (int code in codes)
        {
            var frame = new List<int> { 0 };
            for (int b = 0; b < 5; b++) frame.Add((code >> b) & 1);
            frame.Add(1); // stop (1.5 bits)
            for (int fb = 0; fb < frame.Count; fb++)
            {
                double len = fb == 6 ? 1.5 * spb : spb;
                int a = (int)t, e = (int)(t + len);
                for (int i = a; i < Math.Min(total, e); i++) bits[i] = (sbyte)(frame[fb] == 1 ? 1 : -1);
                t += len;
            }
        }
    }
    return bits;
}

double seconds = 45;
int N = (int)(seconds * Fs);
var iq = new float[2 * N];
double sigma = 0.02;
for (int i = 0; i < 2 * N; i++)
{
    double u1 = 1.0 - rnd.NextDouble(), u2 = rnd.NextDouble();
    iq[i] = (float)(sigma * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
}

void AddCarrier(double freq, double amp, Func<int, double> envAt, Func<int, double>? freqDev = null)
{
    double ph = 0;
    for (int i = 0; i < N; i++)
    {
        double f = freq - Dds + (freqDev?.Invoke(i) ?? 0);
        ph += 2 * Math.PI * f / Fs;
        double a = amp * envAt(i);
        if (a == 0) continue;
        iq[2 * i] += (float)(a * Math.Cos(ph));
        iq[2 * i + 1] += (float)(a * Math.Sin(ph));
    }
}

var e1 = CwEnvelope("CQ TEST IU4JNR IU4JNR ", 28, seconds, 0.5);
var e2 = CwEnvelope("IK2ABC IK2ABC 5NN TU ", 34, seconds, 1.0);
var e3 = CwEnvelope("DE OE1XYZ OE1XYZ K ", 18, seconds, 0.2);
var e4 = CwEnvelope("CQ W1AW W1AW ", 25, seconds, 0.7);
var e5 = CwEnvelope("CQ JA1ZZZ JA1ZZZ ", 40, seconds, 0.3);
AddCarrier(14_026_000, 0.010, i => e1[i]);          // ~18 dB in 100 Hz
AddCarrier(14_026_350, 0.020, i => e2[i]);
AddCarrier(14_027_200, 0.006, i => e3[i]);          // weak
AddCarrier(14_024_000, 0.020, i => e4[i]);          // outside split window
AddCarrier(14_026_700, 0.015, i => e5[i]);          // 40 wpm
var e6 = CwEnvelope("CQ DL5XYZ DL5XYZ ", 26, seconds, 0.4, 14.0);   // stops after 14 s
AddCarrier(14_027_600, 0.012, i => e6[i]);
double[] realFreqs = { 14_026_000, 14_026_350, 14_027_200, 14_024_000, 14_026_700, 14_028_000, 14_027_600 };
var rb = RttyBits("CQ CQ DE DL1ABC DL1ABC K ", seconds);
AddCarrier(14_028_000, 0.012, i => 1, i => rb[i] > 0 ? 0 : -170);   // RTTY, mark = upper

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "  OK   " : "  FAIL ") + what);
    if (!ok) failures++;
}

List<ChannelView> Run(string title, Action<SkimmerEngine> cfg, out List<string> fiveNn, out List<string> calls, out double rtFactor)
{
    var eng = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000 };
    cfg(eng);
    var five = new List<string>(); var cl = new List<string>();
    eng.FiveNnFound += c => five.Add($"{c.FreqHz:F0} {c.Callsign}");
    eng.CallsignFound += c => cl.Add(c.Callsign!);
    var sw = Stopwatch.StartNew();
    int block = 2048;
    var buf = new float[2 * block];
    for (int s = 0; s + block <= N; s += block)
    {
        Array.Copy(iq, 2 * s, buf, 0, 2 * block);
        eng.ProcessIq(buf, block, Fs);
    }
    sw.Stop();
    rtFactor = seconds / sw.Elapsed.TotalSeconds;
    var snap = eng.Snapshot();
    Console.WriteLine($"=== {title}: {snap.Count} channels, {rtFactor:F1}x real time ===");
    var (lo, hi) = eng.GetDecodeRange();
    Console.WriteLine($"    window {lo:F0} - {hi:F0}");
    foreach (var c in snap.OrderBy(c => c.FreqHz))
    {
        string t = c.Text.Length > 70 ? c.Text[^70..] : c.Text;
        Console.WriteLine($"  {c.FreqHz,11:F1} {c.Mode,-4} {(c.Visible ? "" : "(hidden)"),-8} {c.SnrDb,5:F1}dB {c.Wpm,5:F1}wpm  {c.Callsign,-8} |{t}|");
    }
    fiveNn = five; calls = cl;
    var ghosts = snap.Where(c => c.Visible && !realFreqs.Any(f => Math.Abs(f - c.FreqHz) < 30)).ToList();
    Check(ghosts.Count == 0, $"no ghost stations ({ghosts.Count}: {string.Join(" | ", ghosts.Select(g => g.Text))})");
    return snap;
}

// ---- Test 1: split, window +500..+3500, CW+RTTY ----
var s1 = Run("SPLIT 3000 Hz, CW+RTTY", e => { e.Split = true; e.SplitBwHz = 3000; e.Mode = DecodeMode.Both; },
    out var f1, out var c1, out var rt1);
Check(!s1.Any(c => Math.Abs(c.FreqHz - 14_024_000) < 100), "station outside window not decoded");
Check(c1.Contains("IU4JNR"), "IU4JNR found (28 wpm)");
Check(c1.Contains("IK2ABC"), "IK2ABC found (34 wpm)");
Check(c1.Contains("OE1XYZ"), "OE1XYZ found (18 wpm, weak)");
Check(c1.Contains("JA1ZZZ"), "JA1ZZZ found (40 wpm)");
Check(c1.Contains("DL1ABC"), "DL1ABC found (RTTY)");
Check(f1.Any(x => x.Contains("IK2ABC")), "5NN highlighted on IK2ABC");
Check(f1.All(x => !x.Contains("IU4JNR")), "no false 5NN on IU4JNR");
Check(rt1 > 3, "faster than real time");

var dl5 = s1.FirstOrDefault(c => Math.Abs(c.FreqHz - 14_027_600) < 30);
string after = dl5.Text == null ? "" : dl5.Text[(dl5.Text.LastIndexOf("XYZ") + 3)..].Trim();
Check(c1.Contains("DL5XYZ") && after.Length <= 2, $"no ghost characters after DL5XYZ stops (\"{after}\")");

// ---- Test 1b: band limits (RTTY at 14.028 is in the CW segment -> ignored) ----
var s1b = Run("SPLIT 3000 Hz, CW+RTTY, limiti di banda", e =>
{
    e.Split = true; e.SplitBwHz = 3000; e.Mode = DecodeMode.Both; e.UseBandLimits = true;
    e.CwSegments = SunSkim.AppSettings.ParseSegments(new SunSkim.AppSettings().CwSegments);
    e.RttySegments = SunSkim.AppSettings.ParseSegments(new SunSkim.AppSettings().RttySegments);
}, out _, out var c1b, out _);
Check(c1b.Contains("IU4JNR") && !c1b.Contains("DL1ABC"), "band plan: CW decoded, RTTY outside RTTY segment ignored");

// ---- Test 1c: MASTER.DTA ----
var fakeDta = System.Text.Encoding.ASCII.GetBytes("\u0001\u0000IU4JNR\0IK2ABC\0OE1XYZ\0W1AW\0DL5XYZ\0" + string.Concat(Enumerable.Range(0, 200).Select(i => $"K{i}AA\0")));
var master = SunSkim.MasterDb.Parse(fakeDta, "test", DateTime.Now);
Check(master.Contains("IU4JNR") && master.Contains("EA8/IU4JNR") && !master.Contains("JA1ZZZ"), $"MASTER.DTA parsed ({master.Count} calls)");
var s1c = Run("SPLIT 3000 Hz, CW, solo nominativi MASTER", e =>
{
    e.Split = true; e.SplitBwHz = 3000; e.Mode = DecodeMode.Cw; e.IsKnownCall = master.Contains; e.OnlyKnownCalls = true; e.CallRepeats = 3;
}, out _, out var c1c, out _);
Check(c1c.Contains("IK2ABC") && !c1c.Contains("JA1ZZZ"), "only MASTER calls confirmed; known call confirmed at first copy");

// ---- Test 1d: split on, but IK2ABC (5NN) outside the window -> no highlight ----
var s1d = Run("SPLIT 500 Hz (IK2ABC fuori finestra)", e => { e.Split = true; e.SplitBwHz = 500; e.Mode = DecodeMode.Cw; },
    out var f1d, out _, out _);
Check(f1d.Count == 0, "no 5NN highlight outside the split window");

// ---- Test 1e: MASTER.DTA download (server that refuses non-browser clients, then HTML on .DTA -> .SCP fallback) ----
{
    var http = new System.Net.HttpListener();
    http.Prefixes.Add("http://127.0.0.1:40125/");
    http.Start();
    var bigDta = new List<byte>();
    for (int i = 0; i < 3000; i++) { bigDta.AddRange(System.Text.Encoding.ASCII.GetBytes($"K{i / 676}A{(char)('A' + i % 26)}{(char)('A' + i / 26 % 26)}")); bigDta.Add(0); bigDta.Add((byte)(i % 20)); }
    bool htmlMode = false;
    var srv = System.Threading.Tasks.Task.Run(async () =>
    {
        while (http.IsListening)
        {
            System.Net.HttpListenerContext ctx;
            try { ctx = await http.GetContextAsync(); } catch { break; }
            byte[] body; int code = 200;
            string ua = ctx.Request.UserAgent ?? "";
            if (!ua.Contains("Mozilla")) { code = 403; body = System.Text.Encoding.ASCII.GetBytes("forbidden"); }
            else if (ctx.Request.Url!.AbsolutePath.EndsWith(".DTA")) body = htmlMode ? System.Text.Encoding.ASCII.GetBytes("<!DOCTYPE html><html><head></head><body>hi</body></html>") : bigDta.ToArray();
            else body = System.Text.Encoding.ASCII.GetBytes("# SCP\n" + string.Join("\n", Enumerable.Range(0, 2000).Select(i => $"IK{i / 676}X{(char)('A' + i % 26)}{(char)('A' + i / 26 % 26)}")));
            ctx.Response.StatusCode = code;
            await ctx.Response.OutputStream.WriteAsync(body);
            ctx.Response.Close();
        }
    });
    string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sunskimtest" + Environment.ProcessId);
    var dta = SunSkim.MasterDb.DownloadAsync("http://127.0.0.1:40125/MASTER.DTA", System.IO.Path.Combine(tmpDir, "MASTER.DTA")).Result;
    Check(dta.Count >= 3000 && dta.Source.EndsWith(".DTA") && System.IO.File.Exists(System.IO.Path.Combine(tmpDir, "MASTER.DTA")), $"MASTER.DTA downloaded ({dta.Count} calls)");
    htmlMode = true;
    var scp = SunSkim.MasterDb.DownloadAsync("http://127.0.0.1:40125/MASTER.DTA", System.IO.Path.Combine(tmpDir, "MASTER.DTA")).Result;
    Check(scp.Source.EndsWith(".SCP") && scp.Count >= 1000, $"HTML response -> fallback MASTER.SCP ({scp.Count} calls)");
    http.Stop();
}

// ---- Test 2: split, narrow 500 Hz window -> only 14.025.5..14.026.0 ----
var s2 = Run("SPLIT 500 Hz, CW", e => { e.Split = true; e.SplitBwHz = 500; e.Mode = DecodeMode.Cw; },
    out _, out var c2, out _);
Check(s2.All(c => c.FreqHz >= 14_025_495 && c.FreqHz <= 14_026_005), "only signals inside 500 Hz window");
Check(c2.Contains("IU4JNR"), "IU4JNR at window edge decoded");

// ---- Test 3: no split, whole band ----
var s3 = Run("NO SPLIT, full IQ band, CW", e => { e.Split = false; e.Mode = DecodeMode.Cw; },
    out var f3, out var c3, out var rt3);
Check(f3.Count == 0 && s3.All(c => double.IsPositiveInfinity(c.FiveNnAgo)), "no 5NN highlight without split");
Check(c3.Contains("W1AW"), "W1AW decoded without split");

// ---- Test 4: TCI integration with a mock ExpertSDR3 server ----
{
    Console.WriteLine("=== TCI integration (mock server) ===");
    int port = 40123;
    var received = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Start();
    var server = System.Threading.Tasks.Task.Run(async () =>
    {
        var ctx = await listener.GetContextAsync();
        var wsc = await ctx.AcceptWebSocketAsync(null);
        var ws = wsc.WebSocket;
        async System.Threading.Tasks.Task SendText(string t) =>
            await ws.SendAsync(System.Text.Encoding.ASCII.GetBytes(t), System.Net.WebSockets.WebSocketMessageType.Text, true, default);
        await SendText("protocol:ExpertSDR3,1.9;device:SunSDR2PRO;");
        await SendText("dds:0,14020000;vfo:0,0,14025000;vfo:0,1,14026000;split_enable:0,true;ready;");
        var buf = new byte[65536];
        bool started = false;
        var recvTask = System.Threading.Tasks.Task.Run(async () =>
        {
            while (ws.State == System.Net.WebSockets.WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(buf, default);
                if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                foreach (var c in System.Text.Encoding.ASCII.GetString(buf, 0, r.Count).Split(';'))
                    if (c.Trim().Length > 0) received.Enqueue(c.Trim());
            }
        });
        var sw0 = Stopwatch.StartNew();
        while (!started && sw0.ElapsedMilliseconds < 5000)
        {
            started = received.Any(c => c.StartsWith("iq_start:0"));
            await System.Threading.Tasks.Task.Delay(20);
        }
        if (!started) return;
        int blk = 2048;
        var frame = new byte[64 + blk * 8];
        for (int s = 0; s + blk <= N; s += blk)
        {
            BitConverter.GetBytes(0).CopyTo(frame, 0);       // receiver
            BitConverter.GetBytes(Fs).CopyTo(frame, 4);      // sample rate
            BitConverter.GetBytes(3).CopyTo(frame, 8);       // float32
            BitConverter.GetBytes(blk).CopyTo(frame, 20);    // length
            BitConverter.GetBytes(0).CopyTo(frame, 24);      // type IQ
            Buffer.BlockCopy(iq, s * 8, frame, 64, blk * 8);
            await ws.SendAsync(frame, System.Net.WebSockets.WebSocketMessageType.Binary, true, default);
            if ((s / blk) % 8 == 0) await System.Threading.Tasks.Task.Delay(1);
        }
        await System.Threading.Tasks.Task.Delay(800);
        await SendText("split_enable:0,false;");
        await System.Threading.Tasks.Task.Delay(1500);
    });

    var settings = new SunSkim.AppSettings { Mode = "Both", SplitBwHz = 3000 };
    var tci = new SunSkim.TciClient();
    var eng = new SkimmerEngine { Mode = DecodeMode.Both, SplitBwHz = 3000 };
    var telnet = new SunSkim.TelnetServer();
    telnet.Start(7399, false);
    var telnetLines = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var telnetTask = System.Threading.Tasks.Task.Run(() =>
    {
        using var tc = new System.Net.Sockets.TcpClient("127.0.0.1", 7399);
        var st = tc.GetStream();
        var rd = new System.IO.StreamReader(st, System.Text.Encoding.ASCII);
        var sbuf = new System.Text.StringBuilder();
        while (!sbuf.ToString().Contains("login:")) sbuf.Append((char)rd.Read());
        var wb = System.Text.Encoding.ASCII.GetBytes("IU4JNR\r\n");
        st.Write(wb, 0, wb.Length);
        st.ReadTimeout = 30000;
        try { string? l; while ((l = rd.ReadLine()) != null) telnetLines.Enqueue(l); } catch { }
    });
    var spots = new SunSkim.SpotManager(tci, () => settings, telnet);
    var tick = new System.Threading.Timer(_ => { var (lo, hi) = eng.GetDecodeRange(); spots.UpdateMarkers(eng.Split && eng.DdsHz > 0, lo, hi); }, null, 100, 100);
    tci.CommandReceived += (name, a) =>
    {
        switch (name)
        {
            case "dds": eng.DdsHz = SunSkim.TciClient.ParseD(a[1]); break;
            case "vfo": if (a[1] == "0") eng.VfoAHz = SunSkim.TciClient.ParseD(a[2]); else eng.VfoBHz = SunSkim.TciClient.ParseD(a[2]); break;
            case "split_enable": eng.Split = SunSkim.TciClient.ParseB(a[1]); break;
            case "ready": tci.Send("iq_samplerate:48000"); tci.Send("iq_start:0"); break;
        }
    };
    long blocks = 0;
    tci.IqReceived += (d, n, fs, rx) => { System.Threading.Interlocked.Increment(ref blocks); eng.ProcessIq(d, n, fs); };
    eng.CallsignFound += c => spots.Spot(c.Callsign!, c.FreqHz, c.Mode, false, c.SnrDb, c.Wpm, true);
    eng.FiveNnFound += c => spots.Spot(c.Callsign ?? "5NN", c.FreqHz, c.Mode, true, c.SnrDb, c.Wpm);
    tci.Start("127.0.0.1", port);
    server.Wait(120000);
    System.Threading.Thread.Sleep(500);
    tick.Dispose();
    spots.DeleteAll();
    tci.Flush();
    tci.Stop();
    listener.Stop();
    var spotCmds = received.Where(c => c.StartsWith("spot:")).ToList();
    foreach (var c in spotCmds.Take(12)) Console.WriteLine("    -> " + c);

    Check(blocks > 1000, $"IQ binary stream parsed ({blocks} blocks)");
    Check(spotCmds.Any(c => c.StartsWith("spot:IU4JNR,cw,1402600")), "spot IU4JNR sent to radio");
    Check(spotCmds.Any(c => c.StartsWith("spot:DL1ABC,rtty,")), "RTTY spot DL1ABC sent to radio");
    Check(spotCmds.Any(c => c.StartsWith("spot:IK2ABC,cw,") && c.Contains("5NN")), "5NN spot for IK2ABC sent");
    Check(received.Any(c => c.StartsWith("spot_delete:IU4JNR")), "own spots deleted on exit");
    Check(received.Any(c => c.StartsWith("spot:[,cw,14025500,")) && received.Any(c => c.StartsWith("spot:],cw,14028500,")),
        "split window markers [ ] sent at 14025.5 / 14028.5");
    Check(received.Any(c => c == "spot_delete:[") && received.Any(c => c == "spot_delete:]"), "markers deleted when split turned off");
    telnet.Stop();
    telnetTask.Wait(5000);
    foreach (var l in telnetLines.Where(l => l.StartsWith("DX de")).Take(6)) Console.WriteLine("    telnet: " + l);
    Check(telnetLines.Any(l => l.StartsWith("DX de SUNSKIM-#:") && l.Contains("IK2ABC") && l.Contains("14026.4")), "telnet DX-cluster spot for IK2ABC");
    Check(telnetLines.Any(l => l.Contains("DL1ABC") && l.Contains("RTTY")), "telnet RTTY spot");
}

Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : $"{failures} TEST(S) FAILED");
return failures == 0 ? 0 : 1;
