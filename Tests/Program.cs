using System.Threading.Tasks;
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
var eDup = CwEnvelope("CQ TEST IU4JNR IU4JNR ", 28, seconds, 0.5);   // weaker copy of IU4JNR 150 Hz lower
AddCarrier(14_025_850, 0.005, i => eDup[i]);
var e6 = CwEnvelope("CQ DL5XYZ DL5XYZ ", 26, seconds, 0.4, 14.0);   // stops after 14 s
AddCarrier(14_027_600, 0.012, i => e6[i]);
double[] realFreqs = { 14_025_850, 14_026_000, 14_026_350, 14_027_200, 14_024_000, 14_026_700, 14_028_000, 14_027_600 };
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
Check(SkimmerEngine.SimilarCalls("IU4JNR", "IU43NR") && SkimmerEngine.SimilarCalls("IU4JNR", "IU4JN") && !SkimmerEngine.SimilarCalls("IU4JNR", "IK2ABC"), "similar-call rule (one character)");
var iuCh = s1.Where(c => c.Visible && c.Callsign != null && SkimmerEngine.SimilarCalls(c.Callsign, "IU4JNR")).ToList();
Check(iuCh.Count == 1 && Math.Abs(iuCh[0].FreqHz - 14_026_000) < 30,
    $"duplicate call within 200 Hz: only the strongest kept ({string.Join(", ", iuCh.Select(c => $"{c.FreqHz:F0}/{c.SnrDb:F0}dB"))})");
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
var s1b = Run("SPLIT 3000 Hz, CW+RTTY, band limits", e =>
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
var s1c = Run("SPLIT 3000 Hz, CW, MASTER calls only", e =>
{
    e.Split = true; e.SplitBwHz = 3000; e.Mode = DecodeMode.Cw; e.IsKnownCall = master.Contains; e.OnlyKnownCalls = true; e.CallRepeats = 3;
}, out _, out var c1c, out _);
Check(c1c.Contains("IK2ABC") && !c1c.Contains("JA1ZZZ"), "only MASTER calls confirmed; known call confirmed at first copy");

// ---- Test 1f: split, DX station on VFO A: its call is read (no spot, no 5NN from it) ----
SkimmerEngine? dxEng = null;
var s1f = Run("SPLIT, DX on VFO A = 14026.0 (IU4JNR)", e =>
{
    dxEng = e; e.Split = true; e.VfoAHz = 14_026_000; e.SplitOffsetHz = 500; e.SplitBwHz = 2000; e.Mode = DecodeMode.Cw;
}, out var f1f, out var c1f, out _);
Check(dxEng!.DxCallsign == "IU4JNR" && !c1f.Contains("IU4JNR") && Math.Abs(dxEng.DxFreqHz - 14_026_000) < 30,
      $"split: DX call on VFO A decoded ({dxEng.DxCallsign}) and not spotted");

// ---- Test 1e: country filter (cty.dat) ----
var cty = SunSkim.CtyDb.LoadEmbedded()!;
string Cn(string c) => cty.Lookup(c)?.Name ?? "?";
Console.WriteLine($"    cty.dat {cty.Version}: {cty.Entities.Count} entities; IU4JNR={Cn("IU4JNR")} IT9ABC={Cn("IT9ABC")} EA8/IU4JNR={Cn("EA8/IU4JNR")} IU4JNR/P={Cn("IU4JNR/P")} K1ABC={Cn("K1ABC")} JA1ZZZ={Cn("JA1ZZZ")} OE1XYZ={Cn("OE1XYZ")} DL1ABC={Cn("DL1ABC")} KH6ABC={Cn("KH6ABC")} IU4JNR/EA8={Cn("IU4JNR/EA8")}");
Check(cty.Entities.Count > 300 && Cn("IU4JNR") == "Italy" && Cn("IT9ABC") == "Italy" && Cn("IU4JNR/P") == "Italy" &&
      Cn("EA8/IU4JNR") == "Canary Islands" && Cn("IU4JNR/EA8") == "Canary Islands" && Cn("K1ABC") == "United States" &&
      Cn("JA1ZZZ") == "Japan" && Cn("OE1XYZ") == "Austria" && Cn("DL1ABC") == "Fed. Rep. of Germany" && Cn("KH6ABC") == "Hawaii",
      "cty.dat country lookup (prefix, portable, WAE-only skipped)");
var allowedC = new HashSet<string> { "Italy", "Austria" };
var s1e = Run("SPLIT 3000 Hz, CW+RTTY, country filter I + OE", e =>
{
    e.Split = true; e.SplitBwHz = 3000; e.Mode = DecodeMode.Both;
    e.CallAllowed = call => cty.Lookup(call) is { } en && allowedC.Contains(en.Name);
}, out var f1e, out var c1e, out _);
var visCalls = s1e.Where(c => c.Visible).Select(c => c.Callsign).ToList();
Check(c1e.Contains("IU4JNR") && c1e.Contains("OE1XYZ") && !c1e.Contains("JA1ZZZ") && !c1e.Contains("DL1ABC") && !c1e.Contains("DL5XYZ") &&
      visCalls.All(c => c != null && allowedC.Contains(Cn(c))) && f1e.All(x => x.Contains("IK2ABC")),
      $"country filter: only approved countries shown and spotted ({string.Join(" ", c1e.Distinct())})");

// ---- Test 1d: split on, but IK2ABC (5NN) outside the window -> no highlight ----
var s1d = Run("SPLIT 500 Hz (IK2ABC outside the window)", e => { e.Split = true; e.SplitBwHz = 500; e.Mode = DecodeMode.Cw; },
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

// ---- Test 1f: garbage samples (NaN / inf) must not break the engine ----
{
    var eg = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, Split = true, SplitBwHz = 3000 };
    SpectrumFrame? last = null;
    eg.Spectrum += f => last = f;
    var junk = new float[2 * 4096];
    for (int i = 0; i < junk.Length; i++) junk[i] = i % 3 == 0 ? float.NaN : i % 3 == 1 ? float.PositiveInfinity : 1e30f;
    bool ok = true;
    try { for (int k = 0; k < 20; k++) eg.ProcessIq((float[])junk.Clone(), 4096, Fs); }
    catch { ok = false; }
    Check(ok && last != null && last.Db.All(float.IsFinite) && float.IsFinite(last.NoiseDb), "NaN/inf IQ samples are neutralised");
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

    var settings = new SunSkim.AppSettings { Mode = "Both", SplitBwHz = 3000, Host = "127.0.0.1", Port = port };
    var radio = new SunSkim.TciRadio(() => settings);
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
    var spots = new SunSkim.SpotManager(() => radio, () => settings, telnet);
    var tick = new System.Threading.Timer(_ => { eng.Split = radio.Split; var (lo, hi) = eng.GetDecodeRange(); spots.UpdateMarkers(radio.Split && eng.DdsHz > 0, lo, hi); }, null, 100, 100);
    long blocks = 0;
    radio.IqReceived += (d, n, fs) =>
    {
        System.Threading.Interlocked.Increment(ref blocks);
        eng.DdsHz = radio.DdsHz; eng.VfoAHz = radio.VfoAHz; eng.VfoBHz = radio.VfoBHz; eng.Split = radio.Split;
        eng.ProcessIq(d, n, fs);
    };
    eng.CallsignFound += c => spots.Spot(c.Callsign!, c.FreqHz, c.Mode, false, c.SnrDb, c.Wpm, true);
    eng.FiveNnFound += c => spots.Spot(c.Callsign ?? "5NN", c.FreqHz, c.Mode, true, c.SnrDb, c.Wpm);
    radio.Start();
    server.Wait(120000);
    System.Threading.Thread.Sleep(500);
    tick.Dispose();
    spots.DeleteAll();
    radio.Flush();
    radio.Dispose();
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
    Check(telnetLines.Any(l => l.StartsWith("DX de JNRSKM-#:") && l.Contains("IK2ABC") && l.Contains("14026.4")), "telnet DX-cluster spot for IK2ABC");
    Check(telnetLines.Any(l => l.Contains("DL1ABC") && l.Contains("RTTY")), "telnet RTTY spot");
}

// ---- Test 5: FlexRadio SmartSDR (mock radio: TCP API + VITA-49 DAX IQ over UDP) ----
{
    Console.WriteLine("=== SmartSDR integration (mock FlexRadio) ===");
    int fport = 40994;
    var cmds = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var tl = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, fport);
    tl.Start();
    int udpPort = 0;
    var flexSrv = System.Threading.Tasks.Task.Run(async () =>
    {
        using var c = await tl.AcceptTcpClientAsync();
        var ns = c.GetStream();
        var w = new System.IO.StreamWriter(ns, System.Text.Encoding.ASCII) { AutoFlush = true, NewLine = "\n" };
        var rd = new System.IO.StreamReader(ns, System.Text.Encoding.ASCII);
        w.WriteLine("V1.4.0.0"); w.WriteLine("H1A2B3C4D");
        w.WriteLine("S0|radio nickname=FLEX-6600 callsign=IU4JNR");
        w.WriteLine("S0|client 0x11111111 connected local_ptt=1 client_id=ABCD-1234 program=SmartSDR-Win station=PC");
        w.WriteLine("S0|display pan 0x40000000 center=14.020000 bandwidth=0.048000 daxiq_channel=1");
        w.WriteLine("S0|slice 0 in_use=1 RF_frequency=14.025000 mode=CW tx=0 active=1 pan=0x40000000");
        w.WriteLine("S0|slice 1 in_use=1 RF_frequency=14.026000 mode=CW tx=1 active=0 pan=0x40000000");
        int spotN = 0;
        bool streaming = false;
        var reader = System.Threading.Tasks.Task.Run(() =>
        {
            string? l;
            try
            {
                while ((l = rd.ReadLine()) != null)
                {
                    int bar = l.IndexOf('|');
                    string seq = l[1..bar], cmd = l[(bar + 1)..];
                    cmds.Enqueue(cmd);
                    string resp = "";
                    if (cmd.StartsWith("client udpport ")) udpPort = int.Parse(cmd[15..]);
                    if (cmd.StartsWith("stream create type=dax_iq")) { resp = "20000000"; streaming = true; }
                    if (cmd.StartsWith("spot add")) resp = (spotN++).ToString();
                    lock (w) w.WriteLine($"R{seq}|0|{resp}");
                }
            }
            catch { }
        });
        var sw = Stopwatch.StartNew();
        while ((!streaming || udpPort == 0) && sw.ElapsedMilliseconds < 8000) await System.Threading.Tasks.Task.Delay(20);
        if (!streaming || udpPort == 0) return;
        using var udp = new System.Net.Sockets.UdpClient();
        var dst = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, udpPort);
        int per = 256, count = 0;
        var pkt = new byte[28 + per * 8];
        void Put(int o, uint v) { pkt[o] = (byte)(v >> 24); pkt[o + 1] = (byte)(v >> 16); pkt[o + 2] = (byte)(v >> 8); pkt[o + 3] = (byte)v; }
        int total = Math.Min(N, 30 * Fs);
        for (int s0 = 0; s0 + per <= total; s0 += per)
        {
            uint w0 = (1u << 28) | (1u << 27) | (1u << 22) | (1u << 20) | ((uint)(count++ & 15) << 16) | (uint)(pkt.Length / 4);
            Put(0, w0); Put(4, 0x20000000); Put(8, 0x00001C2D); Put(12, 0x534C02E4); Put(16, 0); Put(20, 0); Put(24, 0);
            for (int i = 0; i < 2 * per; i++) BitConverter.GetBytes(iq[2 * s0 + i] * 1e5f).CopyTo(pkt, 28 + 4 * i);   // little-endian, large scale
            if ((s0 / per) % 40 != 7) udp.Send(pkt, pkt.Length, dst);   // simulate one lost packet every 40
            if (count % 3 == 0) await System.Threading.Tasks.Task.Delay(1);
        }
        await System.Threading.Tasks.Task.Delay(1000);
        lock (w) w.WriteLine("S0|slice 1 tx=0");                      // split off
        lock (w) w.WriteLine("S0|slice 0 tx=1");
        await System.Threading.Tasks.Task.Delay(1500);
    });

    var fs = new SunSkim.AppSettings { Source = "Flex", FlexHost = "127.0.0.1", FlexPort = fport, Mode = "Cw", SplitBwHz = 3000 };
    var flex = new SunSkim.FlexRadio(() => fs);
    var feng = new SkimmerEngine { Mode = DecodeMode.Cw, SplitBwHz = 3000 };
    var fspots = new SunSkim.SpotManager(() => flex, () => fs);
    bool sawSplit = false;
    long fblocks = 0;
    flex.IqReceived += (d, n, rate) =>
    {
        fblocks++;
        feng.DdsHz = flex.DdsHz; feng.VfoAHz = flex.VfoAHz; feng.VfoBHz = flex.VfoBHz; feng.Split = flex.Split;
        sawSplit |= flex.Split;
        feng.ProcessIq(d, n, rate);
    };
    feng.CallsignFound += c => fspots.Spot(c.Callsign!, c.FreqHz, c.Mode, false, c.SnrDb, c.Wpm);
    feng.FiveNnFound += c => fspots.Spot(c.Callsign ?? "5NN", c.FreqHz, c.Mode, true, c.SnrDb, c.Wpm);
    var ftick = new System.Threading.Timer(_ => { feng.Split = flex.Split; var (lo, hi) = feng.GetDecodeRange(); fspots.UpdateMarkers(flex.Split && feng.DdsHz > 0, lo, hi); }, null, 100, 100);
    flex.Start();
    var tuner = System.Threading.Tasks.Task.Run(() =>
    {
        var sw2 = Stopwatch.StartNew();
        while (!(sawSplit && !flex.Split) && sw2.ElapsedMilliseconds < 110000) System.Threading.Thread.Sleep(50);
        flex.Tune(0, 14_026_350);
    });
    flexSrv.Wait(120000);
    ftick.Dispose();
    System.Threading.Thread.Sleep(300);
    fspots.DeleteAll();
    System.Threading.Thread.Sleep(300);
    flex.Dispose();
    tl.Stop();
    foreach (var c in cmds.Where(c => c.StartsWith("spot add") || c.StartsWith("stream") || c.StartsWith("client")).Take(12)) Console.WriteLine("    -> " + c.Replace('\u007f', '_'));
    Check(sawSplit && flex.DdsHz == 14_020_000, "SmartSDR: pan centre and split (TX slice != RX slice) read from status");
    Check(cmds.Any(c => c.StartsWith("stream create type=dax_iq daxiq_channel=1")) && cmds.Any(c => c == "client bind client_id=ABCD-1234"), "SmartSDR: bound to GUI client, DAX IQ stream created");
    Check(fblocks > 300, $"SmartSDR: VITA-49 DAX IQ parsed ({fblocks} blocks)");
    Check(cmds.Any(c => c.StartsWith("spot add rx_freq=14.026350 callsign=IK2ABC mode=CW")), "SmartSDR: spot IK2ABC sent to panadapter");
    Check(!cmds.Any(c => c.StartsWith("spot add rx_freq=14.0258")), "SmartSDR: weaker busted copy of IU4JNR not spotted");
    Check(cmds.Any(c => c.StartsWith("spot add rx_freq=14.026350 callsign=IK2ABC mode=CW color=#FFFF3030")), "SmartSDR: 5NN spot (red) for IK2ABC while split on");
    Check(!cmds.Any(c => c.Contains("color=#FFFF3030") && !c.Contains("rx_freq=14.026350")), "SmartSDR: no 5NN spot outside the split window");
    Check(cmds.Any(c => c.StartsWith("spot add rx_freq=14.025500 callsign=[")) && cmds.Any(c => c.StartsWith("spot add rx_freq=14.028500 callsign=]")), "SmartSDR: split window markers sent");
    Check(cmds.Count(c => c.StartsWith("spot remove")) >= 2, "SmartSDR: markers removed when split off");
    Check(cmds.Any(c => c == "slice tune 0 14.026350"), "SmartSDR: click tunes RX slice");
    Console.WriteLine("    livello: " + flex.IqLevel);
    Check(System.Text.RegularExpressions.Regex.IsMatch(flex.Diagnostics, @" [1-9][0-9]* persi"), "SmartSDR: lost UDP packets detected and filled (" + flex.Diagnostics.Split('\n')[0] + ")");
    Check(flex.Diagnostics.Contains(", LE"), "SmartSDR: little-endian payload detected (" + flex.Diagnostics.Replace("\n", " ") + ")");

    // big-endian payload parsed directly
    var fb = new SunSkim.FlexRadio(() => new SunSkim.AppSettings());
    var got = new List<float>();
    fb.IqReceived += (d, n, r) => got.AddRange(d);
    var p2 = new byte[28 + 1024 * 4];
    void P2(int o, uint v) { p2[o] = (byte)(v >> 24); p2[o + 1] = (byte)(v >> 16); p2[o + 2] = (byte)(v >> 8); p2[o + 3] = (byte)v; }
    for (int k = 0; k < 16; k++)
    {
        P2(0, 0x1C500000u | (uint)(p2.Length / 4)); P2(4, 0x20000000); P2(8, 0x00001C2D); P2(12, 0x534C02E4);
        for (int i = 0; i < 1024; i++) P2(28 + 4 * i, (uint)BitConverter.SingleToInt32Bits((float)(0.01 * Math.Sin(0.1 * (k * 1024 + i)))));
        fb.HandleVita(p2);
    }
    Check(got.Count >= 2048 && got.All(v => Math.Abs(v) <= 0.01001) && got.Any(v => Math.Abs(v) > 0.009), "SmartSDR: big-endian payload parsed (" + fb.Diagnostics.Replace("\n", " ") + ")");
}


// ---- Test 6: SmartSDR split semantics ----
{
    Console.WriteLine("=== SmartSDR split / spot rules ===");
    var st = new SunSkim.AppSettings { Source = "Flex" };
    var fr = new SunSkim.FlexRadio(() => st);
    fr.HandleLine("S1|display pan 0x40000000 center=3.535000 daxiq_channel=1");
    fr.HandleLine("S1|slice 0 in_use=1 index_letter=A RF_frequency=3.530000 tx=1 active=1 pan=0x40000000");
    Check(!fr.Split && fr.VfoAHz == 3_530_000, "Flex: single slice with TX -> no split");
    fr.HandleLine("S1|slice 1 in_use=1 index_letter=B RF_frequency=3.550000 tx=0 active=1 pan=0x40000000");
    fr.HandleLine("S1|slice 0 active=0");
    Check(!fr.Split && fr.VfoAHz == 3_550_000, "Flex: listening on B with TX on A -> no split, VFO A = active slice");
    fr.HandleLine("S1|slice 1 tx=1");
    fr.HandleLine("S1|slice 0 tx=0");
    Check(fr.Split && fr.VfoAHz == 3_530_000 && fr.VfoBHz == 3_550_000, "Flex: SPLIT (TX on B) -> split, VFO A = slice A, VFO B = slice B");
    fr.HandleLine("S1|slice 1 in_use=0");
    fr.HandleLine("S1|slice 0 tx=1 active=1");
    Check(!fr.Split, "Flex: split removed -> no split");

    // spot deleted after 60 s (here 1 s) of silence, kept while the station transmits; SmartSDR spots can be disabled
    var fake = new FakeRadio { Kind = "Flex" };
    var ss = new SunSkim.AppSettings { SpotSilenceSec = 1 };
    var sm = new SunSkim.SpotManager(() => fake, () => ss);
    sm.Spot("IK2ABC", 3_545_000, SigMode.Cw, false, 20, 30);
    sm.Spot("OE1XYZ", 3_546_000, SigMode.Cw, false, 20, 30);
    for (int k = 0; k < 6; k++) { System.Threading.Thread.Sleep(300); sm.Touch("OE1XYZ", 3_546_000); sm.Expire(); }
    Check(fake.Deleted.Contains("IK2ABC") && !fake.Deleted.Contains("OE1XYZ"), "spot of a silent call deleted, active call kept");
    ss.FlexSendSpots = false;
    int before = fake.Sent.Count;
    sm.Spot("DL1ABC", 3_547_000, SigMode.Cw, false, 20, 30);
    Check(fake.Sent.Count == before, "spots to SmartSDR panadapter can be turned off");
}

// ---- Test 7: multiple sessions have separate settings ----
{
    SunSkim.AppSettings.Session = 1;
    var s1s = SunSkim.AppSettings.Load();
    s1s.TelnetPort = 7300; s1s.FlexDaxIqChannel = 1; s1s.MarkerStart = "["; s1s.MarkerEnd = "]"; s1s.Host = "10.0.0.5";
    s1s.Save();
    SunSkim.AppSettings.Session = 3;
    var p3 = System.IO.Path.Combine(SunSkim.AppSettings.Dir, "settings_3.json");
    if (System.IO.File.Exists(p3)) System.IO.File.Delete(p3);
    var s3s = SunSkim.AppSettings.Load();
    Check(s3s.Host == "10.0.0.5" && s3s.TelnetPort == 7302 && s3s.FlexDaxIqChannel == 3 && s3s.MarkerStart == "[3" && s3s.MarkerEnd == "]3",
        $"session 3 starts from session 1 settings with its own port/DAX/markers ({s3s.TelnetPort}, DAX {s3s.FlexDaxIqChannel}, {s3s.MarkerStart}{s3s.MarkerEnd})");
    s3s.TelnetPort = 7400; s3s.Save();
    SunSkim.AppSettings.Session = 1;
    Check(SunSkim.AppSettings.Load().TelnetPort == 7300, "session settings files are independent");
    SunSkim.AppSettings.Session = 3;
    Check(SunSkim.AppSettings.Load().TelnetPort == 7400, "session 3 keeps its own settings");
    System.IO.File.Delete(p3);
    SunSkim.AppSettings.Session = 1;
}

// ---- Test 8: English user interface ----
{
    SunSkim.L.Set(true);
    bool ok = SunSkim.L.T("Pulisci") == "Clear" && SunSkim.L.T("Connetti") == "Connect" &&
              SunSkim.L.F("La sessione {0} di JNR_SKM è già aperta.", 2) == "JNR_SKM session 2 is already open." &&
              SunSkim.L.T("Inizio finestra JNR_SKM") == "JNR_SKM window start";
    SunSkim.L.Set(false);
    Check(ok && SunSkim.L.T("Pulisci") == "Pulisci", "English / Italian user interface texts");
}

// ---- Test 9: callsign labels under the horizontal waterfall, up to 3 rows ----
{
    var li = new List<SunSkim.LabelLayout.Item>
    {
        new(500, 120, 10), new(520, 120, 50), new(540, 120, 1000), new(560, 120, 5), new(900, 120, 1), new(5, 120, 1)
    };
    var pl = SunSkim.LabelLayout.Assign(li, 1000, 3);
    bool noOverlap = true;
    for (int i = 0; i < pl.Length; i++)
        for (int j = i + 1; j < pl.Length; j++)
            if (pl[i].Row >= 0 && pl[i].Row == pl[j].Row && pl[i].Left < pl[j].Left + 120 && pl[j].Left < pl[i].Left + 120) noOverlap = false;
    Check(noOverlap && pl[2].Row == 0 && pl[4].Row == 0 && pl.Count(p => p.Row >= 0) >= 5 && pl.All(p => p.Row < 3) && pl[5].Left >= 0,
        $"labels: 5NN first on row 0, overlaps spread over 3 rows ({string.Join(" ", pl.Select(p => $"r{p.Row}@{p.Left:0}"))})");
}

// ---- Test 9b: vote on repeated readings (cases from a real SmartSDR log) ----
{
    (string? call, List<string> shown) Vote(string text, Func<string, bool>? known = null)
    {
        var ta = new TextAnalyzer { RepeatsRequired = 2, IsKnown = known, IsValidPrefix = c => cty.Lookup(c) != null };
        var shown = new List<string>();
        foreach (char ch in text + " ") { ta.Feed(ch, out _, out bool nc); if (nc) shown.Add(ta.Callsign!); }
        return (ta.Callsign, shown);
    }
    var cases = new (string text, string want, Func<string, bool>? known)[]
    {
        ("CQ IZ8E IZ8EYP IZ8EYP I8EYP IZ8P IZ8EYP TEST IZ8EYP I8EYP", "IZ8EYP", null),
        ("SV4R V4RTG SV4RTG S4RTG SV4RTG SV4I SV4RTG V4LTG SV4RTG", "SV4RTG", null),
        ("OH3G H3GD OH3GD OH3GD H3GD OH3GD", "OH3GD", null),
        ("CQ EA5AAFK EA5AAF EA5AAF", "EA5AAF", null),
        ("TU DF1XCDE DF1XC DF1XC", "DF1XC", null),
        ("L7MAJ DL7MAJ DL7MAJ L7MAJ DL7MAJ", "DL7MAJ", null),
        ("R6OU RK6O RK6OU RK6OU RK6E RK6OU", "RK6OU", null),
        ("I8EYP I8EYP IZ8EYP", "IZ8EYP", c => c == "IZ8EYP"),
        ("TK2ABC IK2ABC IK2ABC 5NN IK2ABC", "IK2ABC", null),
        ("IU4JNR IU4JNR IU4JNR IK2ABC IK2ABC IK2ABC IK2ABC IK2ABC", "IK2ABC", null),
    };
    bool allOk = true;
    foreach (var (text, want, known) in cases)
    {
        var (call, shown) = Vote(text, known);
        bool ok = call == want && shown.Count <= 3 && shown.Count(x => x != want && !SunSkim.Dsp.TextAnalyzer.IsFragment(x, want)) <= 1;
        Console.WriteLine($"    {(ok ? "ok " : "BAD")} {want,-8} <- {string.Join(" > ", shown)}");
        allOk &= ok;
    }
    Check(allOk, "vote on repeated readings: the sensible call wins (IZ8EYP, SV4RTG, OH3GD, EA5AAF, DF1XC …)");
    Check(SunSkim.Dsp.TextAnalyzer.IsFragment("I8EYP", "IZ8EYP") && SunSkim.Dsp.TextAnalyzer.IsFragment("SV4I", "SV4RTG") &&
          SunSkim.Dsp.TextAnalyzer.IsFragment("H3GD", "OH3GD") && !SunSkim.Dsp.TextAnalyzer.Related("IU4JNR", "IK2ABC") &&
          !SunSkim.Dsp.TextAnalyzer.Related("DL7MAJ", "DL5XYZ"), "partial-copy rules");
}

// ---- Test 10: external DX cluster relayed through the telnet server with the country filter ----
{
    var p1 = SunSkim.ClusterClient.ParseLine("DX de IK4XYZ-#:  14025.0  JA1ZZZ       CW 18 dB 25 WPM CQ             1512Z");
    var p2 = SunSkim.ClusterClient.ParseLine("DX de W3LPL:     7012.5  I2ABC        tnx qso                        0901Z JN45");
    Check(p1 != null && p1.Call == "JA1ZZZ" && Math.Abs(p1.FreqHz - 14_025_000) < 1 && p1.Spotter == "IK4XYZ" && p1.Comment.StartsWith("CW 18 dB") &&
          p2 != null && p2.Call == "I2ABC" && p2.Spotter == "W3LPL" && SunSkim.ClusterClient.ParseLine("To ALL de IK4XYZ: hello") == null,
          "cluster 'DX de' lines parsed");

    var cl = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 7398);
    cl.Start();
    string? loginSeen = null; string? cmdSeen = null;
    var clusterSrv = System.Threading.Tasks.Task.Run(() =>
    {
        using var c = cl.AcceptTcpClient();
        var st = c.GetStream();
        void W(string x) { var b = System.Text.Encoding.ASCII.GetBytes(x); st.Write(b, 0, b.Length); }
        var rd = new System.IO.StreamReader(st, System.Text.Encoding.ASCII);
        W("Welcome to the test cluster\r\nlogin: ");
        loginSeen = rd.ReadLine();
        cmdSeen = rd.ReadLine();
        W("Hello " + loginSeen + "\r\n");
        W("DX de IK4XYZ:     14025.0  JA1ZZZ       CW 18 dB 25 WPM CQ             1512Z\r\n");
        W("DX de W3LPL:       7012.5  I2ABC        tnx qso                        0901Z JN45\r\n");
        W("DX de DL1AA:      21030.0  OE3XYZ       599                            0902Z\r\n");
        W("DX de DL1AA:      21031.0  DL9ZZ        599                            0902Z\r\n");
        System.Threading.Thread.Sleep(1500);
    });
    var tel2 = new SunSkim.TelnetServer();
    tel2.Start(7397, false);
    var got = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var reader = System.Threading.Tasks.Task.Run(() =>
    {
        using var tc = new System.Net.Sockets.TcpClient("127.0.0.1", 7397);
        var st = tc.GetStream();
        var rd = new System.IO.StreamReader(st, System.Text.Encoding.ASCII);
        var sb2 = new System.Text.StringBuilder();
        while (!sb2.ToString().Contains("login:")) sb2.Append((char)rd.Read());
        var wb = System.Text.Encoding.ASCII.GetBytes("IU4JNR\r\n"); st.Write(wb, 0, wb.Length);
        st.ReadTimeout = 6000;
        try { string? l; while ((l = rd.ReadLine()) != null) got.Enqueue(l); } catch { }
    });
    System.Threading.Thread.Sleep(500);
    var allowedT = new HashSet<string> { "Italy", "Austria" };
    Func<string, bool> filt = call => cty.Lookup(call) is { } en && allowedT.Contains(en.Name);
    var cc = new SunSkim.ClusterClient();
    cc.SpotReceived += sp => { if (filt(sp.Call)) tel2.Broadcast(SunSkim.TelnetServer.FormatSpot(sp.Spotter, sp.FreqHz, sp.Call, sp.Comment, sp.Utc)); };
    cc.Start("127.0.0.1", 7398, "iu4jnr", "set/skimmer");
    clusterSrv.Wait(10000);
    reader.Wait(10000);
    var linkState = cc.State; var lastSpot = cc.LastSpotUtc;
    cc.Stop(); tel2.Stop(); cl.Stop();
    var dx = got.Where(l => l.StartsWith("DX de")).ToList();
    foreach (var l in dx) Console.WriteLine("    telnet <- " + l);
    Check(loginSeen == "IU4JNR" && cmdSeen == "set/skimmer" && cc.SpotCount == 4, $"cluster login + commands ({loginSeen}, {cmdSeen}, {cc.SpotCount} spots)");
    Check(dx.Count == 2 && dx.Any(l => l.Contains("I2ABC") && l.Contains("W3LPL")) && dx.Any(l => l.Contains("OE3XYZ")) && !dx.Any(l => l.Contains("JA1ZZZ") || l.Contains("DL9ZZ")),
          "cluster spots relayed to telnet clients with the country filter");
    Check(linkState is SunSkim.ClusterClient.LinkState.Online or SunSkim.ClusterClient.LinkState.Error && lastSpot != default && cc.State == SunSkim.ClusterClient.LinkState.Off,
          $"cluster link indicator state ({linkState})");
    var bad = new SunSkim.ClusterClient();
    bad.Start("127.0.0.1", 7396, "IU4JNR", "");
    for (int w = 0; w < 100 && bad.State != SunSkim.ClusterClient.LinkState.Error; w++) System.Threading.Thread.Sleep(100);   // Windows retries a refused connection for ~2 s
    Check(bad.State == SunSkim.ClusterClient.LinkState.Error && bad.LastError.Length > 0, $"cluster indicator shows an error when the cluster is unreachable ({bad.LastError})");
    bad.Stop();
    string pp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jnr_presets_test.json");
    var presets = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { ["Contest Sicilia"] = new() { "Italy" }, ["DACH"] = new() { "Austria", "Fed. Rep. of Germany", "Switzerland" } };
    SunSkim.CountryPresets.Save(presets, pp);
    var back = SunSkim.CountryPresets.Load(pp);
    Check(back.Count == 2 && back["dach"].Count == 3 && back["Contest Sicilia"][0] == "Italy", "country filter presets saved and recalled");
}

// ---- Test 12: TEST / DXPed mode, RBN Aggregator output ----
{
    var E = SkimmerEngine.CallsCq;
    Check(E("TEST IU4JNR IU4JNR", "IU4JNR") && E("IU4JNR TEST", "IU4JNR") && E("CQ CQ DE IU4JNR K", "IU4JNR") &&
          E("QRZ? IU4JNR", "IU4JNR") && E("CQ TEST IU4JNR", "IU4JNR") &&
          !E("IK2ABC DE IU4JNR 5NN", "IU4JNR") && !E("IU4JNR 5NN TU", "IU4JNR") && !E("TEST DE IK2ABC IU4JNR 5NN 15", "IU4JNR"),
          "TEST mode: calling TEST / CQ / QRZ before or after the call");
    var st = new SunSkim.AppSettings();
    Check(!st.IsTest && st.EffectiveSilenceSec == 60, "DXPed default: spots deleted after 60 s of silence");
    st.OperatingMode = "TEST";
    Check(st.IsTest && st.EffectiveSilenceSec == 40, "TEST: 30 s white border + 10 s → deleted at 40 s");
    Check(SunSkim.SpotManager.RbnSpotter("iu4jnr") == "IU4JNR-#" && SunSkim.SpotManager.RbnSpotter("IU4JNR-#") == "IU4JNR-#", "RBN spotter name CALL-#");

    // telnet server in Aggregator mode: CW Skimmer greeting, spotter CALL-#, only known calls when asked, no 5NN
    var tr = new SunSkim.TelnetServer { AggregatorMode = true, OperatorCall = "IU4JNR", OperatorGrid = "JN54AB", OperatorQth = "Italy", SoftwareVersion = "1.3.2", SkimmedRange = () => (14_000_000, 14_070_000) };
    tr.Start(7395, false);
    var rs = new SunSkim.AppSettings { TelnetEnabled = true, TelnetPort = 7395, RbnEnabled = true, RbnCall = "iu4jnr", RbnOnlyMaster = true, SendSpots = false };
    var rsm = new SunSkim.SpotManager(() => null, () => rs, tr) { IsKnown = c => c == "IK2ABC" };
    string greet = ""; var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var rd = System.Threading.Tasks.Task.Run(() =>
    {
        using var tc = new System.Net.Sockets.TcpClient("127.0.0.1", 7395);
        var stm = tc.GetStream(); var r = new System.IO.StreamReader(stm, System.Text.Encoding.ASCII);
        var sb3 = new System.Text.StringBuilder();
        while (!sb3.ToString().Contains("callsign:")) sb3.Append((char)r.Read());
        greet = sb3.ToString();
        // the Aggregator asks SKIMMER/SETT, even before signing in, then signs in
        // ...with Enter sent as CR NUL and no LF, as the Aggregator does
        var wb = System.Text.Encoding.ASCII.GetBytes("SKIMMER/SETT\r\0IU4JNR\r\0"); stm.Write(wb, 0, wb.Length);
        stm.ReadTimeout = 3000;
        try { string? l; while ((l = r.ReadLine()) != null) lines.Enqueue(l); } catch { }
    });
    System.Threading.Thread.Sleep(800);
    rsm.Spot("IK2ABC", 14_026_400, SigMode.Cw, false, 29, 34, true);
    rsm.Spot("JA1ZZZ", 14_027_100, SigMode.Cw, false, 22, 28, true);       // not in MASTER.DTA: not sent
    rsm.Spot("5NN", 14_028_000, SigMode.Cw, true, 20, 30);
    // the same call again within 10 minutes: not sent if it moved less than 200 Hz, sent if it moved 200 Hz or more
    rsm.Spot("IK2ABC", 14_026_550, SigMode.Cw, false, 29, 34, true);     // +150 Hz: not sent
    rsm.Touch("IK2ABC", 14_026_550);                                       // still on the air, +150 Hz: not sent
    rsm.Spot("IK2ABC", 14_026_700, SigMode.Cw, false, 29, 34, true);     // +300 Hz: sent
    rd.Wait(6000); tr.Stop();
    var rl = lines.Where(l => l.StartsWith("DX de")).ToList();
    foreach (var l in rl) Console.WriteLine("    rbn <- " + l);
    Check(greet.Contains("Please enter your callsign:") && greet.StartsWith("Welcome to the Skimmer Server Telnet cluster port!\r\nSkimmer Server v.1.6.0.145 is operated by") && !greet.Contains("\r\n\r\n") && greet.Contains("Skimmer Server v.1.6.0.145 is operated by JNR_SKM, IU4JNR\r\nin Italy (JN54AB)\r\nPlease enter your callsign:") &&
          rl.Count == 2 && rl[0].StartsWith("DX de IU4JNR-#:") && rl[0].Contains("IK2ABC") && rl[0].Contains("CQ"),
          "RBN Aggregator output: Skimmer Server greeting, spotter IU4JNR-#, only confirmed known calls, no 5NN");
    Check(lines.Any(l => l.Trim().StartsWith("SETT: vlNormal 14000.0-14070.0")), "RBN: SKIMMER/SETT answered (the Aggregator forwards nothing without it)");
    // SNR first and no mode, time at column 70, like CW Skimmer: "DX de IU4JNR-#:  14026.4  IK2ABC         29 dB  34 WPM  CQ   1634Z"
    Check(rl.Count == 2 && rl[1].Contains("14026.7") && rl[1].Contains("IK2ABC"),
          "RBN: same call sent again within 10 minutes only after moving 200 Hz or more");
    Check(rl.Count >= 1 && !rl[0].Contains(" CW ") && System.Text.RegularExpressions.Regex.IsMatch(rl[0].Substring(39), @"^\s*29 dB  34 WPM  CQ\s+\d{4}Z$") &&
          rl[0].Length == 75 && rl[0][74] == 'Z', "RBN: spot line in CW Skimmer layout (SNR before speed, no mode, fixed columns)");
}

// ---- Test 13: stable labels, 44 WPM limit ----
{
    var LI = new List<SunSkim.LabelLayout.Item>();
    LI.Add(new SunSkim.LabelLayout.Item(500, 100, 10));   // A, higher priority
    LI.Add(new SunSkim.LabelLayout.Item(510, 100, 5));    // B, overlapping
    var keep = SunSkim.LabelLayout.Assign(LI, 1000, 3, preferred: new[] { 1, 0 }, neverHide: true);
    var crowd = SunSkim.LabelLayout.Assign(new List<SunSkim.LabelLayout.Item> { new(500, 100, 3), new(505, 100, 2), new(510, 100, 1) }, 1000, 1, neverHide: true);
    Check(keep[0].Row == 1 && keep[1].Row == 0 && crowd.All(p => p.Row == 0), "labels keep their row and are never hidden for lack of room");
    var ws = new SunSkim.AppSettings { TelnetEnabled = false, SendSpots = false };
    var wsm = new SunSkim.SpotManager(() => null, () => ws);
    wsm.Spot("IK2ABC", 14_026_000, SigMode.Cw, false, 20, 46);
    bool fastDropped = !wsm.Has("IK2ABC");
    wsm.Spot("IK2ABC", 14_026_000, SigMode.Cw, false, 20, 40);
    Check(fastDropped && wsm.Has("IK2ABC") && SkimmerEngine.DefaultMaxWpm == 44, "CW faster than 44 WPM is never spotted");

    // pile-up on one frequency (IU4JNR log 23/12, 1825.3 kHz): the DX spot stays while its call is still being sent
    var ps = new SunSkim.AppSettings { TelnetEnabled = false, SendSpots = false, SpotSilenceSec = 1 };
    var psm = new SunSkim.SpotManager(() => null, () => ps);
    psm.Spot("VK6LW", 1_825_331, SigMode.Cw, false, 39, 20, true);
    psm.Spot("HA8RD", 1_825_300, SigMode.Cw, false, 33, 22);
    System.Threading.Thread.Sleep(1300);
    psm.TouchHeard(1_825_300, "CQ VK6LW UP HA8RD HA8RD 5NN TU VK6LW ");    // channel now labelled HA8RD
    psm.Spot("HB9BLQ", 1_826_500, SigMode.Cw, false, 30, 22);
    psm.TouchHeard(1_826_500, "HB9BLQX ");                                  // not a whole call: no match
    psm.Expire();
    Check(psm.Has("VK6LW") && psm.Has("HA8RD"), "pile-up: a spot whose call is still in the channel text is kept alive");

    // one wild speed reading does not delete a station; a speed that stays above 44 WPM does
    var fch = new SkimChannel { Mode = SigMode.Cw, Cw = new CwDecoder(1000) };   // speed 25: limit -1 makes it "too fast"
    bool Step(double t, bool keying) { if (keying) fch.LastChar = t; return fch.TooFast(-1, t); }
    bool early = false;
    for (double t = 1; t < 8.9; t += 0.5) early |= Step(t, true);
    bool late = Step(9.5, true), reset = !fch.TooFast(1000, 9.6);
    var sil = new SkimChannel { Mode = SigMode.Cw, Cw = new CwDecoder(1000), LastChar = 0 };   // listening: nothing decoded
    bool silentFast = false;
    for (double t = 3; t < 60; t += 0.5) silentFast |= sil.TooFast(-1, t);
    Check(!early && late && reset && !silentFast,
          $"speed above the limit deletes a station only after {SkimmerEngine.FastHoldSec:0} s of keying, never while it is silent");
}

// ---- Test 13c: a weak ghost of a strong station does not delete its spot (IU4JNR log 23/12, S53R 3506.587 / 3506.608) ----
{
    var real = new ChannelView(1, SigMode.Cw, 3_506_587, 46, 25, "CQ S53R S53R", "S53R", double.PositiveInfinity, 0.5, true, true, false);
    var ghost = new ChannelView(2, SigMode.Cw, 3_506_608, 2, 52, "S53R E", "S53R", double.PositiveInfinity, 0.5, true, false, true);
    var snapG = new List<ChannelView> { real, ghost };
    Check(SunSkim.SpotManager.StillHeard(snapG, "S53R", ghost.FreqHz, ghost.Id) && !SunSkim.SpotManager.StillHeard(snapG, "S53R", real.FreqHz, real.Id) &&
          !SunSkim.SpotManager.StillHeard(new List<ChannelView> { ghost }, "S53R", ghost.FreqHz, ghost.Id),
          "a too-fast ghost 21 Hz from the real station does not delete the station's spot");
    var working = real with { Callsign = "LZ1FA", Text = "CQ S53R LZ1FA 5NN TU S53R" };     // the real channel now shows the station it works
    Check(SunSkim.SpotManager.StillHeard(new List<ChannelView> { working, ghost }, "S53R", ghost.FreqHz, ghost.Id),
          "...also when the real channel shows the call of the station it is working");
}

// ---- Test 13d: a spot lives while its channel is on the air; a busted copy from the same channel is replaced ----
{
    var cs = new SunSkim.AppSettings { TelnetEnabled = false, SendSpots = false, SpotSilenceSec = 1 };
    var csm = new SunSkim.SpotManager(() => null, () => cs);
    csm.Spot("HA8RM", 3_504_948, SigMode.Cw, false, 57, 25, true, 7);    // run station, channel 7
    csm.Spot("VK6LW", 3_504_960, SigMode.Cw, false, 30, 22, true, 7);    // another station on the same channel (pile-up)
    csm.Spot("RA6LIE", 3_521_028, SigMode.Cw, false, 21, 36, true, 9);   // busted copy, channel 9
    csm.Spot("RA6LUU", 3_521_028, SigMode.Cw, false, 31, 20, true, 9);   // right copy, same channel
    bool bustedGone = !csm.Has("RA6LIE") && csm.Has("RA6LUU");
    for (int i = 0; i < 4; i++) { System.Threading.Thread.Sleep(500); csm.TouchChannel(7, 3_504_950); csm.TouchChannel(9, 3_521_030); csm.Expire(); }
    bool kept = csm.Has("HA8RM") && csm.Has("VK6LW") && csm.Has("RA6LUU");
    System.Threading.Thread.Sleep(1300); csm.Expire();
    Check(bustedGone && kept && !csm.Has("HA8RM") && SunSkim.SpotManager.CloseCall("RA6LIE", "RA6LUU") && !SunSkim.SpotManager.CloseCall("HA8RD", "HB9BLQ"),
          "spot kept while its channel is on the air (whatever call it shows), busted copy replaced, deleted after the silence");
    Console.WriteLine("    spot log: " + SunSkim.SpotManager.LogPath);
}

// ---- Test 13e: IQ continuity meter (missing IQ shows in the status line and in the spot log) ----
{
    var m = new SunSkim.IqLevelMeter();
    var blk = new float[2 * 960];                                  // 10 ms at 96 kHz
    var sw2 = Stopwatch.StartNew();
    int k = 0;
    while (sw2.ElapsedMilliseconds < 5300)
    {
        if (k++ % 2 == 0) m.Update(blk, 96000);                    // only half the blocks arrive
        System.Threading.Thread.Sleep(10);
    }
    Console.WriteLine($"    {m}");
    Check(m.Received > 0.2f && m.Received < 0.8f && m.ToString().Contains("%"), "IQ meter reports a stream with missing samples");
}

// ---- Test 13f: all decoders busy with weak signals: a strong new station still gets one ----
{
    double secs2 = 24; int N2 = (int)(secs2 * Fs);
    var iq2 = new float[2 * N2];
    var r2 = new Random(5);
    for (int i = 0; i < 2 * N2; i++) { double u1 = 1.0 - r2.NextDouble(), u2 = r2.NextDouble(); iq2[i] = (float)(0.02 * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
    void Add2(double f, double a, float[] env)
    {
        double ph = 0;
        for (int i = 0; i < N2; i++) { ph += 2 * Math.PI * (f - Dds) / Fs; double v = a * env[Math.Min(i, env.Length - 1)]; if (v == 0) continue; iq2[2 * i] += (float)(v * Math.Cos(ph)); iq2[2 * i + 1] += (float)(v * Math.Sin(ph)); }
    }
    for (int w = 0; w < 4; w++) Add2(14_021_000 + w * 1500, 0.006, CwEnvelope("TEST TEST ", 22, secs2, 0.2 + w * 0.1));   // weak, no callsign
    Add2(14_027_000, 0.04, CwEnvelope("CQ IK2ABC IK2ABC ", 25, secs2, 6.0));                                                // strong, arrives later
    var e2b = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw, MaxChannels = 4 };
    var got2 = new List<string>();
    e2b.CallsignFound += c => got2.Add(c.Callsign!);
    var b2 = new float[2 * 2048];
    for (int s0 = 0; s0 + 2048 <= N2; s0 += 2048) { Array.Copy(iq2, 2 * s0, b2, 0, b2.Length); e2b.ProcessIq(b2, 2048, Fs); }
    Console.WriteLine($"    busy decoders: evicted {e2b.Evicted}, calls {string.Join(",", got2.Distinct())}");
    Check(got2.Contains("IK2ABC") && e2b.Evicted > 0, "all decoders busy with weak signals: a strong new station takes a weak channel's place");
}

// ---- Test 13g: a station that pauses (listening) keeps its channel and label ----
{
    double secs3 = 82; int N3 = (int)(secs3 * Fs);
    var iq3 = new float[2 * N3];
    var r3 = new Random(9);
    for (int i = 0; i < 2 * N3; i++) { double u1 = 1.0 - r3.NextDouble(), u2 = r3.NextDouble(); iq3[i] = (float)(0.02 * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
    var on = CwEnvelope("CQ HA8RD HA8RD ", 21, secs3, 0.5, 10.0);       // calls for ~10 s
    var on2 = CwEnvelope("CQ HA8RD HA8RD ", 21, secs3, 75.0);           // then listens ~60 s and calls again
    double ph3 = 0;
    for (int i = 0; i < N3; i++) { ph3 += 2 * Math.PI * (14_026_000 - Dds) / Fs; double v = 0.03 * Math.Max(on[i], on2[i]); if (v == 0) continue; iq3[2 * i] += (float)(v * Math.Cos(ph3)); iq3[2 * i + 1] += (float)(v * Math.Sin(ph3)); }
    foreach (double CL in new[] { 0.0, 120.0 })
    {
    var eng3 = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw, LingerSec = 20, CallLingerSec = CL };
    var b3 = new float[2 * 2048];
    bool shownInPause = false; var ids = new HashSet<int>();
    for (int s0 = 0; s0 + 2048 <= N3; s0 += 2048)
    {
        Array.Copy(iq3, 2 * s0, b3, 0, b3.Length); eng3.ProcessIq(b3, 2048, Fs);
        double tt = (double)s0 / Fs;
        foreach (var c in eng3.Snapshot().Where(c => c.Callsign == "HA8RD")) { ids.Add(c.Id); if (tt > 60 && tt < 72 && c.Visible) shownInPause = true; }
    }
    if (CL == 0) Check(!shownInPause, "(control) without the longer hold the label of a silent station goes after 20 s");
    else Check(shownInPause && ids.Count == 1, $"a station listening for 60 s keeps its channel and label ({ids.Count} channel(s))");
    }
}

// ---- Test 13h: first, unconfirmed reading = candidate (blinking box), confirmed = callsign (steady box) ----
{
    var ta = new TextAnalyzer();
    foreach (char ch in "CQ HA8RD ") ta.Feed(ch, out _, out _);
    bool first = ta.Callsign == null && ta.Candidate == "HA8RD";
    foreach (char ch in "HA8RD ") ta.Feed(ch, out _, out _);
    Check(first && ta.Callsign == "HA8RD" && ta.Candidate == null, "first reading is a candidate, the confirmed call replaces it");
}

// ---- Test 13i: a broad signal (SSB / wideband QRM) does not fill the decoders ----
{
    double secs4 = 16; int N4 = (int)(secs4 * Fs);
    var iq4 = new float[2 * N4];
    var r4 = new Random(21);
    for (int i = 0; i < 2 * N4; i++) { double u1 = 1.0 - r4.NextDouble(), u2 = r4.NextDouble(); iq4[i] = (float)(0.02 * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
    // 2.4 kHz of "voice": 200 tones with random phases and a random slow amplitude each
    var fr = new double[200]; var ph = new double[200]; var am = new double[200];
    for (int k = 0; k < 200; k++) { fr[k] = 14_021_000 + k * 12 + r4.NextDouble() * 6; ph[k] = r4.NextDouble() * 6.28; am[k] = 0.004 + 0.004 * r4.NextDouble(); }
    for (int i = 0; i < N4; i++)
    {
        double vi = 0, vq = 0;
        double env = 0.6 + 0.4 * Math.Sin(2 * Math.PI * 1.3 * i / Fs);
        for (int k = 0; k < 200; k += 1) { double a = 2 * Math.PI * (fr[k] - Dds) * i / Fs + ph[k]; vi += am[k] * Math.Cos(a); vq += am[k] * Math.Sin(a); }
        iq4[2 * i] += (float)(env * vi); iq4[2 * i + 1] += (float)(env * vq);
    }
    var eCw = CwEnvelope("CQ OK1PI OK1PI ", 25, secs4, 0.5);
    double ph4 = 0;
    for (int i = 0; i < N4; i++) { ph4 += 2 * Math.PI * (14_027_000 - Dds) / Fs; double v = 0.03 * eCw[i]; if (v == 0) continue; iq4[2 * i] += (float)(v * Math.Cos(ph4)); iq4[2 * i + 1] += (float)(v * Math.Sin(ph4)); }
    int broadWithout = 0;
    foreach (double PROM in new[] { 0.0, 5.0 }) {
    var eng4 = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw, MinProminenceDb = PROM };
    var got4 = new List<string>(); eng4.CallsignFound += c => got4.Add(c.Callsign!);
    var b4 = new float[2 * 2048]; int maxBroad = 0;
    for (int s0 = 0; s0 + 2048 <= N4; s0 += 2048)
    {
        Array.Copy(iq4, 2 * s0, b4, 0, b4.Length); eng4.ProcessIq(b4, 2048, Fs);
        maxBroad = Math.Max(maxBroad, eng4.Snapshot().Count(c => c.FreqHz > 14_021_100 && c.FreqHz < 14_023_300));
    }
    Console.WriteLine($"    broad signal: at most {maxBroad} channels on it, {eng4.BroadPeaks} broad peaks ignored, calls {string.Join(",", got4.Distinct())}");
    Console.WriteLine($"    (prominence {PROM})");
    if (PROM == 0) broadWithout = maxBroad;
    else Check(maxBroad * 2 <= broadWithout && got4.Contains("OK1PI"), $"a broad signal takes less than half the decoders ({maxBroad} instead of {broadWithout}); the CW station beside it is decoded");
    }
}

// ---- Test 13b: spot lifetime is the same with RBN on or off ----
foreach (bool rbnOn in new[] { false, true })
{
    var ls = new SunSkim.AppSettings { TelnetEnabled = rbnOn, TelnetPort = 7391, RbnEnabled = rbnOn, RbnCall = "IU4JNR", SendSpots = false, SpotSilenceSec = 2 };
    var lt = rbnOn ? new SunSkim.TelnetServer { AggregatorMode = true } : null;
    lt?.Start(7391, false);
    var lsm = new SunSkim.SpotManager(() => null, () => ls, lt);
    lsm.Spot("VK6LW", 1_825_300, SigMode.Cw, false, 30, 22, true);
    bool alive = true;
    for (int i = 0; i < 8; i++) { System.Threading.Thread.Sleep(500); lsm.Touch("VK6LW", 1_825_310); lsm.Expire(); alive &= lsm.Has("VK6LW"); }
    System.Threading.Thread.Sleep(1200); lsm.Expire();
    bool early = lsm.Has("VK6LW");
    System.Threading.Thread.Sleep(1300); lsm.Expire();
    Check(alive && early && !lsm.Has("VK6LW"), $"RBN {(rbnOn ? "on" : "off")}: spot kept while on the air, deleted only after the silence time");
    lt?.Stop();
}

// ---- Test 18: text cleaning (error runs, DE and greetings glued to the call) ----
{
    string C(string x, string sep = "\n") => SunSkim.Dsp.TextCleaner.Clean(x, null, sep);
    Check(C("CQ TEST EEE IU4JNR E EE EEEEE K") == "CQ TEST\nIU4JNR\nK", "cleaning: runs of E are cut out and split the text: " + C("CQ TEST EEE IU4JNR E EE EEEEE K").Replace("\n", "|"));
    Check(C("DEIU4JNR K") == "DE IU4JNR K", "cleaning: DEIU4JNR -> DE IU4JNR (" + C("DEIU4JNR K") + ")");
    Check(C("IU4JNRGM") == "IU4JNR GM", "cleaning: IU4JNRGM -> IU4JNR GM (" + C("IU4JNRGM") + ")");
    Check(C("TNX IK2ABCGA 73") == "TNX IK2ABC GA 73", "cleaning: call + GA (" + C("TNX IK2ABCGA 73") + ")");
    Check(C("IU4JNR EEEE", " ") == "IU4JNR" && C("EEEIU4JNR") == "IU4JNR", "cleaning: error run next to a call");
    Check(C("CQ DE W1AW W1AW K") == "CQ DE W1AW W1AW K", "cleaning: normal text untouched");
    Check(C("599 TTT 5NN") == "599\n5NN" || C("599 TTT 5NN") == "599 5NN", "cleaning: repeated letters are noise (" + C("599 TTT 5NN").Replace("\n", "|") + ")");
    Check(C("IU4JNR IU4JNR IU4JNRPSE FBIU4JNR") == "IU4JNR IU4JNR IU4JNR PSE FB IU4JNR", "cleaning: a call already copied glued to abbreviations (" + C("IU4JNR IU4JNR IU4JNRPSE FBIU4JNR") + ")");
    var tb = new SunSkim.Dsp.TextAnalyzer { RepeatsRequired = 2 };
    foreach (char ch in "IU4JNR IU4JNR IU4JNRPSE IU4JNRQRZ ") tb.Feed(ch, out _, out _);
    Check(tb.Callsign == "IU4JNR" && tb.ScoreOf("IU4JNRPSE") == 0, "analyzer: known call glued to PSE / QRZ stays the same call (" + tb.Callsign + ")");
    var ta = new SunSkim.Dsp.TextAnalyzer { RepeatsRequired = 2 };
    foreach (char ch in "CQ DEIU4JNRGM IU4JNRGM ") ta.Feed(ch, out _, out _);
    Check(ta.Callsign == "IU4JNR", "analyzer: call found inside DE...GM glued words (" + ta.Callsign + ")");
}

// ---- Test 19: last three 5NN (colours, trend, radio markers) and Ham Alert ----
{
    var tr = new SunSkim.Dsp.FiveNnTrail { LifeSec = 300 };
    tr.Add(14_026_000, 10); tr.Add(14_026_300, 20); tr.Add(14_025_700, 30); tr.Add(14_027_000, 40);
    var it = tr.Items();
    Check(tr.Count == 3 && it[0].F == 14_027_000 && it[0].Rank == 0 && it[2].F == 14_026_300 && it[2].Rank == 2, "5NN trail: three markers, the newest is rank 0, the oldest dropped");
    tr.Add(14_027_020, 50);
    Check(tr.Count == 3 && tr.Items()[0].F == 14_027_020, "5NN trail: a 5NN within 60 Hz moves the marker");
    Check(tr.Trend(14_026_000) == 1 && tr.Trend(14_028_000) == -1 && tr.Trend(14_027_010) == -1, "5NN trail: trend right / left of VFO B");
    tr.Prune(10_000);
    Check(tr.Count == 0 && tr.Trend(14_026_000) == 0, "5NN trail: markers expire");

    var fr = new FakeRadio();
    var st = new SunSkim.AppSettings { ShowFiveNnMarks = true, TrendBar = true, MarksToRadio = true, TrendToRadio = true };
    var sm = new SunSkim.SpotManager(() => fr, () => st);
    sm.UpdateFiveNnMarks(new[] { (14_026_000.0, 0), (14_025_000.0, 1), (14_024_000.0, 2) });
    Check(fr.Sent.Count == 3 && fr.Sent.Distinct().Count() == 3, "5NN markers: three spots with distinct labels on the radio");
    sm.UpdateFiveNnMarks(new[] { (14_027_000.0, 0), (14_026_000.0, 1), (14_025_000.0, 2) });
    Check(fr.Sent.Count == 6 && fr.Deleted.Count == 3, "5NN markers: a new 5NN moves every marker (old ones deleted)");
    sm.UpdateFiveNnMarks(Array.Empty<(double, int)>());
    Check(fr.Deleted.Count == 6, "5NN markers: all deleted when none is left");
    int sent0 = fr.Sent.Count;
    sm.UpdateTrend(1, 14_030_000);
    Check(fr.Sent.Count == sent0 + 1 && fr.Sent.Last().StartsWith("\u25BA"), "Trend Bar: right arrow beside VFO B");
    sm.UpdateTrend(0, 14_030_000);
    Check(fr.Deleted.Last().StartsWith("\u25BA"), "Trend Bar: arrow removed when there is no trend");

    // the 5NN spot on the radio: replaced by a newer one, goes after the set time
    var fr5 = new FakeRadio();
    var st5 = new SunSkim.AppSettings { Spot5nnSec = 5 };
    var sm5 = new SunSkim.SpotManager(() => fr5, () => st5);
    sm5.Spot("5NN", 14_026_000, SigMode.Cw, true, 20, 28);
    sm5.Spot("IK2ABC", 14_026_500, SigMode.Cw, true, 20, 28);
    Check(fr5.Deleted.Contains("5NN") && fr5.Sent.Count(x => x == "IK2ABC") == 1, "5NN spot: the anonymous 5NN goes when a newer 5NN appears");
    sm5.Spot("W1AW", 14_027_000, SigMode.Cw, true, 20, 28);
    Check(fr5.Sent.Count(x => x == "IK2ABC") == 2 && !fr5.Deleted.Contains("IK2ABC"), "5NN spot: a called station keeps its spot (normal colour) when a newer 5NN appears");
    System.Threading.Thread.Sleep(5200);
    int before = fr5.Sent.Count(x => x == "W1AW");
    sm5.Expire5nn();
    Check(fr5.Sent.Count(x => x == "W1AW") == before + 1, "5NN spot: after the set time the 5NN colour goes, the spot stays");
    var stT = new SunSkim.AppSettings { TrendBar = true, TrendToRadio = true, TrendSymbolRight = "->" };
    var stOff = new SunSkim.AppSettings { ShowFiveNnMarks = true, TrendBar = true };
    var frOff = new FakeRadio();
    var smOff = new SunSkim.SpotManager(() => frOff, () => stOff);
    smOff.UpdateFiveNnMarks(new[] { (14_026_000.0, 0) }); smOff.UpdateTrend(1, 14_030_000);
    Check(frOff.Sent.Count == 0, "markers: nothing goes to the radio panadapter unless the experimental box is ticked");
    var frT = new FakeRadio();
    new SunSkim.SpotManager(() => frT, () => stT).UpdateTrend(1, 14_030_000);
    Check(frT.Sent.Count == 1 && frT.Sent[0].StartsWith("->"), "Trend Bar: the symbol is the one chosen");

    Check(SunSkim.TciRadio.ToAscii("\u25BC") == "v" && SunSkim.TciRadio.ToAscii("\u21D0 \u21D2") == "<= =>" && SunSkim.TciRadio.ToAscii("\u25C4\u200B") == "<" && SunSkim.TciRadio.ToAscii("\u00E8") == "?", "TCI: spot labels are plain ASCII");
    Check(SunSkim.SpotManager.FiveNnLabel("\u25BC", 0) != SunSkim.SpotManager.FiveNnLabel("\u25BC", 1) && SunSkim.TciRadio.ToAscii(SunSkim.SpotManager.FiveNnLabel("\u25BC", 2)).StartsWith("v  "), "5NN marker labels differ by trailing spaces");

    // Ham Alert
    var ha = new SunSkim.AppSettings { HamAlertEnabled = true, HamAlertToken = "123456:ABCDEFGH", HamAlertChatId = "42", HamAlertMinIntervalSec = 1 };
    var got = new List<string>();
    using var hal = new SunSkim.HamAlert(() => ha) { Transport = (tok, chat, text, ct) => { lock (got) got.Add(chat + ":" + text); return Task.FromResult((true, "")); } };
    bool a1 = hal.Notify(SunSkim.HamAlertKind.FiveNnSlice, "5NN slice B 14026.00 kHz", "k1");
    bool a2 = hal.Notify(SunSkim.HamAlertKind.FiveNnSlice, "5NN slice B 14026.00 kHz", "k1");
    bool a3 = hal.Notify(SunSkim.HamAlertKind.Wanted, "Wanted ZA1A", "k2");
    ha.HamAlertWanted = false;
    bool a4 = hal.Notify(SunSkim.HamAlertKind.Wanted, "Wanted VP8", "k3");
    Check(a1 && !a2 && a3 && !a4, "Ham Alert: same key not repeated, disabled kinds ignored");
    System.Threading.Thread.Sleep(3500);
    lock (got) Check(got.Count == 2 && got[0].StartsWith("42:JNR_SKM: 5NN slice B"), "Ham Alert: queued messages are sent in order (" + got.Count + ")");
    Check(SunSkim.HamAlert.IsWanted("ZA1A", "VP8, ZA; 3Y0*") && SunSkim.HamAlert.IsWanted("3Y0J", "VP8 3Y0*") && !SunSkim.HamAlert.IsWanted("IU4JNR", "VP8 ZA") && !SunSkim.HamAlert.IsWanted("K1ABC", ""), "Ham Alert: wanted calls and prefixes");
    var (cid, _) = SunSkim.HamAlert.ParseChatId("{\"ok\":true,\"result\":[{\"update_id\":1,\"message\":{\"chat\":{\"id\":-100123,\"type\":\"group\"}}},{\"update_id\":2,\"message\":{\"chat\":{\"id\":987654,\"type\":\"private\"}}}]}");
    Check(cid == "987654", "Ham Alert: chat id read from getUpdates (" + cid + ")");
    var off = new SunSkim.AppSettings();
    using var hoff = new SunSkim.HamAlert(() => off);
    Check(!hoff.Notify(SunSkim.HamAlertKind.Link, "x", "kk"), "Ham Alert: nothing is sent while it is disabled");
}

// ---- Test 14: what's new (two languages, this release and the previous one) ----
{
    var en = SunSkim.WhatsNew.Sections(SunSkim.WhatsNew.Load(true), 2);
    var it = SunSkim.WhatsNew.Sections(SunSkim.WhatsNew.Load(false), 2);
    Console.WriteLine($"    what's new EN: {string.Join(", ", en.Select(x => x.Title))} / IT: {string.Join(", ", it.Select(x => x.Title))}");
    Check(en.Count == 2 && it.Count == 2 && en[0].Title == it[0].Title && en[1].Title == it[1].Title &&
          en[0].Lines.Count > 0 && it[0].Lines.Count > 0 && !it[0].Lines.Any(l => l.Contains("**")),
          "what's new: latest and previous release, English and Italian changelogs in step");
}

// ---- Test 15: SDRconnect (SDRplay) WebSocket API, 768 kS/s full IQ decimated around the VFO ----
{
    Console.WriteLine("=== SDRconnect (mock server) ===");
    int port = 40155, Fd = 768_000;
    double center = 14_000_000, vfo = 14_025_000, secs = 22;
    int Nd = (int)(secs * Fd);
    var raw = new short[2 * Nd];
    var rr = new Random(77);
    var eA = CwEnvelope("CQ TEST IU4JNR IU4JNR ", 28, secs, 0.5);
    var eB = CwEnvelope("CQ W1AW W1AW ", 25, secs, 0.7);
    var eZ = CwEnvelope("CQ ZZ9ZZ ZZ9ZZ ", 25, secs, 0.3);
    // (freq, amplitude, envelope): ZZ9ZZ is 97 kHz above the VFO, outside the 96 kHz band: it would alias onto 14026 kHz without the filter
    var sigs = new (double f, double a, float[] env)[] { (14_026_000, 0.010, eA), (14_024_000, 0.020, eB), (14_122_000, 0.20, eZ) };
    var ph = new double[sigs.Length];
    for (int i = 0; i < Nd; i++)
    {
        double u1 = 1.0 - rr.NextDouble(), u2 = rr.NextDouble();
        double ni = 0.02 * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2), nq = 0.02 * Math.Sqrt(-2 * Math.Log(u1)) * Math.Sin(2 * Math.PI * u2);
        double vi = ni, vq = nq;
        int k48 = Math.Min(eA.Length - 1, i / 16);
        for (int j = 0; j < sigs.Length; j++)
        {
            ph[j] += 2 * Math.PI * (sigs[j].f - center) / Fd;
            double a = sigs[j].a * sigs[j].env[k48];
            if (a == 0) continue;
            vi += a * Math.Cos(ph[j]); vq += a * Math.Sin(ph[j]);
        }
        raw[2 * i] = (short)Math.Clamp(vi * 32767, -32768, 32767);
        raw[2 * i + 1] = (short)Math.Clamp(vq * 32767, -32768, 32767);
    }
    var got = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Start();
    var server = System.Threading.Tasks.Task.Run(async () =>
    {
        var ctx = await listener.GetContextAsync();
        var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
        async System.Threading.Tasks.Task Txt(string t) =>
            await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(t), System.Net.WebSockets.WebSocketMessageType.Text, true, default);
        var rbuf = new byte[8192];
        var recv = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                while (ws.State == System.Net.WebSockets.WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(rbuf, default);
                    if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                    got.Enqueue(System.Text.Encoding.UTF8.GetString(rbuf, 0, r.Count));
                }
            }
            catch { }
        });
        var t0 = Stopwatch.StartNew();
        while (!got.Any(m => m.Contains("iq_stream_enable")) && t0.ElapsedMilliseconds < 5000) await System.Threading.Tasks.Task.Delay(20);
        await Txt("{\"event_type\":\"get_property_response\",\"property\":\"device_sample_rate\",\"value\":\"768000\"}");
        await Txt("{\"event_type\":\"get_property_response\",\"property\":\"device_center_frequency\",\"value\":\"14000000\"}");
        await Txt("{\"event_type\":\"property_changed\",\"property\":\"device_vfo_frequency\",\"value\":\"14025000\"}");
        await Txt("{\"event_type\":\"get_property_response\",\"property\":\"started\",\"value\":\"true\"}");
        await System.Threading.Tasks.Task.Delay(200);
        int blk = 16384;
        var frame = new byte[2 + blk * 4];
        var sw1 = Stopwatch.StartNew();
        for (int s = 0; s + blk <= Nd; s += blk)
        {
            frame[0] = 2; frame[1] = 0;                          // type 2 = IQ
            Buffer.BlockCopy(raw, s * 4, frame, 2, blk * 4);
            await ws.SendAsync(frame, System.Net.WebSockets.WebSocketMessageType.Binary, true, default);
            // pace at about 4x real time, so the measured rate is a real rate
            double due = (s + blk) / (double)Fd / 4 * 1000;
            int wait = (int)(due - sw1.ElapsedMilliseconds);
            if (wait > 0) await System.Threading.Tasks.Task.Delay(wait);
        }
        await System.Threading.Tasks.Task.Delay(1500);
    });
    var st = new SunSkim.AppSettings { Source = "SdrConnect", SdrcHost = "127.0.0.1", SdrcPort = port, SdrcIqKHz = 96, Mode = "Cw" };
    var radio = new SunSkim.SdrConnectRadio(() => st);
    var eng = new SkimmerEngine { Mode = DecodeMode.Cw };
    var calls = new System.Collections.Concurrent.ConcurrentBag<(string c, double f)>();
    eng.CallsignFound += c => calls.Add((c.Callsign!, c.FreqHz));
    int outRate = 0;
    radio.IqReceived += (d, n, fs) =>
    {
        outRate = fs;
        eng.DdsHz = radio.DdsHz; eng.VfoAHz = radio.VfoAHz; eng.VfoBHz = radio.VfoBHz; eng.Split = false;
        eng.ProcessIq(d, n, fs);
    };
    radio.Start();
    server.Wait(120000);
    System.Threading.Thread.Sleep(300);
    Console.WriteLine($"    {radio.Diagnostics}; calls: {string.Join(", ", calls.Select(x => $"{x.c}@{x.f:F0}").Distinct())}");
    radio.Tune(0, 14_027_500);
    System.Threading.Thread.Sleep(300);
    radio.Dispose();
    listener.Stop();
    Check(got.Any(m => m.Contains("\"iq_stream_enable\"") && m.Contains("true")), "SDRconnect: IQ stream requested");
    Check(outRate == 96000 && Math.Abs(radio.DdsHz - 14_025_000) < 1, $"SDRconnect: 768 kS/s decimated to {outRate} S/s around the VFO");
    Check(calls.Any(x => x.c == "IU4JNR" && Math.Abs(x.f - 14_026_000) < 40) && calls.Any(x => x.c == "W1AW" && Math.Abs(x.f - 14_024_000) < 40),
        "SDRconnect: IU4JNR and W1AW decoded at the right frequency");
    Check(!calls.Any(x => x.c == "ZZ9ZZ"), "SDRconnect: strong station outside the band filtered out (no alias)");
    Check(got.Any(m => m.Contains("device_vfo_frequency") && m.Contains("14027500")), "SDRconnect: click tunes the VFO (set_property)");
}

// ---- Test 16: DeepCW (neural decoder) front end and stitching against the reference decoder ----
{
    using var gz = new System.IO.Compression.GZipStream(typeof(FakeRadio).Assembly.GetManifestResourceStream("deepcw_golden.gz")!, System.IO.Compression.CompressionMode.Decompress);
    var ms = new System.IO.MemoryStream(); gz.CopyTo(ms); var br = new System.IO.BinaryReader(new System.IO.MemoryStream(ms.ToArray()));
    float[] ReadF(int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = br.ReadSingle(); return a; }
    int na = br.ReadInt32(); var audio = ReadF(na);
    int nsteps = br.ReadInt32();
    var stitch = new DeepCwStitcher(12.0);
    string all = ""; bool stepsOk = true;
    for (int i = 0; i < nsteps; i++)
    {
        int sf = br.ReadInt32(), es = br.ReadInt32(), of = br.ReadInt32(), fin = br.ReadInt32(), tl = br.ReadInt32();
        var lg = ReadF(of * DeepCw.Classes);
        string exp = System.Text.Encoding.UTF8.GetString(br.ReadBytes(tl));
        if (i < nsteps - 1 && stitch.WindowStartFrame(es) != sf) stepsOk = false;
        stitch.AddWindow(sf, lg, of, fin == 1);
        string? t = stitch.Take(fin == 1, out _, out bool lead);
        string got = string.IsNullOrEmpty(t) ? "" : (lead && all.Length > 0 ? " " : "") + t;
        if (got != exp) { stepsOk = false; Console.WriteLine($"   step {i}: expected '{exp}' got '{got}'"); }
        all += got;
    }
    Check(stepsOk && all == "CQ TEST DE IU4JNR K UA3XYZ 599 123", $"DeepCW stitching reproduces the reference decoder step by step ('{all}')");

    int s0 = br.ReadInt32(), len = br.ReadInt32(), fr = br.ReadInt32();
    var refSpec = ReadF(fr * 65); var maskSpec = ReadF(fr * 65);
    var fe = new DeepCwFrontEnd();
    var mine = fe.Compute(audio, s0, len, -1, out int fr2);
    double maxDiff = 0;
    for (int i = 0; i < refSpec.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(refSpec[i] - mine[i]));
    Check(fr2 == fr && maxDiff < 2e-3, $"DeepCW spectrogram equals the reference ({fr} frames, max difference {maxDiff:0.0000})");
    var mm = fe.Compute(audio, s0, len, 6, out _);
    double dm = 0;
    for (int f = 0; f < fr; f++) for (int b = 26; b <= 38; b++) dm = Math.Max(dm, Math.Abs(maskSpec[f * 65 + b] - mm[f * 65 + b]));
    double fillMean = 0; int fn = 0;
    for (int f = 0; f < fr; f++) for (int b = 0; b < 20; b++) { fillMean += mm[f * 65 + b]; fn++; }
    fillMean /= fn;
    Check(dm < 2e-3 && fillMean > 0.65 && fillMean < 0.9, $"DeepCW masked spectrogram: band equals the reference ({dm:0.0000}), the rest is noise (mean {fillMean:0.00})");
}

// ---- Test 16b: engine with DeepCW streams (the network is replaced by a tone-edge detector) ----
{
    var old = DeepCw.Model;
    DeepCw.Model = new FakeDeepCw();
    var eng = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, UseDeepCw = true, GhostFilter = 0, Mode = DecodeMode.Cw };
    int block = 2048; var buf = new float[2 * block]; int fedBlocks = 0;
    for (int s = 0; s + block <= N; s += block)
    {
        Array.Copy(iq, 2 * s, buf, 0, 2 * block);
        eng.ProcessIq(buf, block, Fs);
        if (++fedBlocks % 12 == 0) System.Threading.Thread.Sleep(12);
    }
    for (int i = 0; i < 40; i++) { Array.Clear(buf); eng.ProcessIq(buf, block, Fs); System.Threading.Thread.Sleep(10); }
    var snap = eng.Snapshot();
    foreach (var c in snap.OrderBy(c => c.FreqHz)) Console.WriteLine($"      {c.FreqHz:F0} {c.SnrDb:F0}dB len={c.Text.Length} '{(c.Text.Length > 30 ? c.Text[..30] : c.Text)}'");
    var iuc = snap.Where(c => Math.Abs(c.FreqHz - 14_026_000) < 30 && c.Mode == SigMode.Cw).OrderByDescending(c => c.Text.Length).FirstOrDefault();
    string txt = iuc.Text ?? "";
    int es = txt.Count(c => c == 'E');
    Console.WriteLine($"    fake model calls {FakeDeepCw.Calls}, max tone level {FakeDeepCw.MaxM:0.0}, marks {FakeDeepCw.Marks}, channels {snap.Count}");
    Console.WriteLine($"    DeepCW channel 14026000: {es} elements, text '{(txt.Length > 50 ? txt[..50] : txt)}'");
    Check(es >= 15 && txt.All(c => c == 'E' || c == ' '), "DeepCW channel: text comes from the network (tone at the right bin), not from the classic decoder");
    Check(snap.Count(c => c.Text.Length > 0 && c.Text.Any(ch => ch != 'E' && ch != ' ')) == 0, "no classic text on any DeepCW channel");
    DeepCw.Model = old;
}

// ---- Test 17: slice decoders (independent windows that follow the VFO) ----
{
    Console.WriteLine("=== slice decoders ===");
    var eng = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw };
    int block = 2048; var buf = new float[2 * block];
    for (int s0 = 0; s0 + block <= N; s0 += block)
    {
        Array.Copy(iq, 2 * s0, buf, 0, 2 * block);
        eng.SetSlices(new[] { ("A", 14_026_020.0), ("B", 14_026_350.0), ("C", 14_040_000.0) });   // A is 20 Hz off the signal
        eng.ProcessIq(buf, block, Fs);
    }
    var sv = eng.SliceViews();
    var sa = sv.First(x => x.Name == "A"); var sb = sv.First(x => x.Name == "B");
    Console.WriteLine($"    A {sa.FreqHz:F0} '{sa.Text.Trim()[..Math.Min(40, sa.Text.Trim().Length)]}' | B {sb.FreqHz:F0} '{sb.Text.Trim()[..Math.Min(40, sb.Text.Trim().Length)]}'");
    Check(sa.Text.Contains("IU4JNR") && Math.Abs(sa.FreqHz - 14_026_000) < 12, "slice A decodes IU4JNR and tunes onto the signal 20 Hz from the VFO");
    Check(sb.Text.Contains("IK2ABC") && !double.IsPositiveInfinity(sb.FiveNnAgo), "slice B reads IK2ABC and the 5NN is flagged");
    Check(sa.Text.Contains("IK2ABC") == false && !double.IsFinite(sa.FiveNnAgo), "slice A is independent of slice B (no 5NN from the other slice)");
    Check(sv.First(x => x.Name == "C").Text.Trim().Length == 0 && sv.Count == 3, "slice C on an empty frequency decodes nothing");

    // VFO jump: the window starts again on the new frequency
    var eng2 = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw };
    for (int s0 = 0; s0 + block <= N; s0 += block)
    {
        Array.Copy(iq, 2 * s0, buf, 0, 2 * block);
        eng2.SetSlices(new[] { ("A", s0 < N / 2 ? 14_024_000.0 : 14_026_000.0) });
        eng2.ProcessIq(buf, block, Fs);
    }
    var jv = eng2.SliceViews()[0].Text;
    int nl = jv.IndexOf('\n');
    Check(!jv.Contains("W1AW") && jv.Contains("IU4JNR"), "VFO jump: the text of the old frequency is gone, the new frequency is decoded (" + jv.Trim().Replace("\n", "|") + ")");
    // and back: the QSO that is on the old frequency comes back
    var eng3 = new SkimmerEngine { DdsHz = Dds, VfoAHz = VfoA, VfoBHz = VfoA + 1000, Mode = DecodeMode.Cw };
    for (int s0 = 0; s0 + block <= N; s0 += block)
    {
        Array.Copy(iq, 2 * s0, buf, 0, 2 * block);
        eng3.SetSlices(new[] { ("A", s0 < N / 3 ? 14_024_000.0 : s0 < 2 * N / 3 ? 14_026_000.0 : 14_024_000.0) });
        eng3.ProcessIq(buf, block, Fs);
    }
    var bv = eng3.SliceViews()[0].Text;
    Check(bv.Contains("W1AW"), "VFO back on the first frequency: its text is recovered (" + bv.Trim().Replace("\n", "|") + ")");
}

// ---- Test 11: update check (versions, GitHub release JSON) ----
{
    var V = SunSkim.UpdateChecker.ParseVersion;
    string json = """{"tag_name":"JNR_SKM_V1.2","draft":false,"prerelease":false,"html_url":"https://github.com/IU4JNR/JNR_SKIM/releases/tag/JNR_SKM_V1.2","assets":[{"name":"JNR_SKM_V1.2.exe","browser_download_url":"https://x/a.exe"},{"name":"JNR_SKM_V1.2_Setup.exe","browser_download_url":"https://x/JNR_SKM_V1.2_Setup.exe"}]}""";
    var rel = SunSkim.UpdateChecker.ParseRelease(json);
    bool ok = V("JNR_SKM_V1.1.0") == new Version(1, 1, 0) && V("V1.2") == new Version(1, 2, 0) && V("1.0.2-beta1") == new Version(1, 0, 2) &&
              SunSkim.UpdateChecker.IsNewer(new Version(1, 1, 0), "1.0.2") && SunSkim.UpdateChecker.IsNewer(new Version(1, 1, 0), "1.1.0-beta1") &&
              !SunSkim.UpdateChecker.IsNewer(new Version(1, 1, 0), "1.1") && !SunSkim.UpdateChecker.IsNewer(new Version(1, 0, 2), "1.1") &&
              rel != null && rel.Display == "1.2" && rel.SetupUrl == "https://x/JNR_SKM_V1.2_Setup.exe" &&
              SunSkim.UpdateChecker.ParseRelease(json.Replace("\"prerelease\":false", "\"prerelease\":true")) == null;
    Check(ok, "program update check: version compare and release parsing");
}

Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : $"{failures} TEST(S) FAILED");
return failures == 0 ? 0 : 1;

sealed class FakeDeepCw : IDeepCwModel
{
    public static int Calls; public static double MaxM; public static int Marks;
    public float[] Run(float[] spec, int frames)
    {
        Calls++;
        int outFrames = (frames - 1) / 2 + 1;
        var o = new float[outFrames * DeepCw.Classes];
        bool prev = false;
        for (int j = 0; j < outFrames; j++)
        {
            int f = Math.Min(frames - 1, 2 * j);
            double m = 0;
            for (int b = DeepCw.ToneBin - 2; b <= DeepCw.ToneBin + 2; b++) m = Math.Max(m, spec[f * DeepCw.Bins + b] * 5);
            MaxM = Math.Max(MaxM, m / 5);
            bool on = m / 5 > 1.6; if (on && !prev) Marks++;
            int cls = on && !prev ? 18 : DeepCw.Blank;    // 'E' at the start of every mark
            prev = on;
            o[j * DeepCw.Classes + cls] = 10f;
        }
        return o;
    }
}

sealed class FakeRadio : SunSkim.IRadioSource
{
    public string Kind { get; set; } = "TCI";
    public List<string> Sent = new(), Deleted = new();
    public bool IsConnected => true;
    public bool IqRunning => true;
    public string LastError => "";
    public string DeviceName => "";
    public string Endpoint => "";
    public string Diagnostics => "";
    public SunSkim.IqLevelMeter IqLevel { get; } = new();
    public double DdsHz => 0;
    public double VfoAHz => 0;
    public double VfoBHz => 0;
    public bool Split => false;
#pragma warning disable CS0067
    public event Action<bool>? ConnectionChanged;
    public event Action<float[], int, int>? IqReceived;
#pragma warning restore CS0067
    public void Start() { }
    public void Stop() { }
    public void SendSpot(string label, double freqHz, string mode, int argb, string text) => Sent.Add(label);
    public void DeleteSpot(string label) => Deleted.Add(label);
    public void Tune(int vfo, double freqHz) { }
    public void Flush() { }
    public void Dispose() { }
}
