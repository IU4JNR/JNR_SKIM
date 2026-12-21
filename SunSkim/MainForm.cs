using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

public sealed class MainForm : Form
{
    private AppSettings _s;
    private IRadioSource _radio = null!;
    private readonly SkimmerEngine _eng = new();
    private readonly SpotManager _spots;
    private readonly TelnetServer _telnet = new();
    private volatile MasterDb? _master;
    private int _telnetPortRunning = -1;
    private bool _telnetRemoteRunning;
    private readonly BlockingCollection<(float[] iq, int n, int fs)> _iqQueue = new(boundedCapacity: 1000);
    private long _dspDrops;
    private readonly ConcurrentQueue<SpectrumFrame> _specQueue = new();
    private readonly ConcurrentQueue<string> _alerts = new();
    private Thread? _dspThread;
    private volatile bool _running = true;
    private long _iqBlocks;

    private readonly BandMapPanel _map = new() { Dock = DockStyle.Fill };
    private readonly Label _lblConn = new() { AutoSize = true, Text = "● TCI", Margin = new Padding(3, 6, 6, 3) };
    private readonly Label _lblSplit = new() { AutoSize = true, Text = "SPLIT OFF", Margin = new Padding(3, 6, 6, 3), Padding = new Padding(3, 0, 3, 0) };
    private readonly ComboBox _cmbSrc = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 62 };
    private readonly ComboBox _cmbMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly ComboBox _cmbBw = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly NumericUpDown _numThr = new() { Minimum = 3, Maximum = 30, DecimalPlaces = 0, Width = 46, Value = 10 };
    private readonly CheckBox _chkTop = new() { Text = L.T("In primo piano"), AutoSize = true, Margin = new Padding(3, 5, 3, 3) };
    private readonly Button _btnClear = new() { Text = L.T("Pulisci"), AutoSize = true };
    private readonly Button _btnSettings = new() { Text = "⚙", Width = 30 };
    private readonly Button _btnNew = new() { Text = "+", Width = 30 };
    private readonly Button _btnConnect = new() { Text = L.T("Connetti"), AutoSize = true };
    private readonly Label _lblInfo = new() { Dock = DockStyle.Top, Height = 20, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0) };
    private readonly Label _lblAlert = new() { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleCenter, Text = "" };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private DateTime _alertUntil = DateTime.MinValue;
    private bool _alertIs5nn;
    private DateTime _lastExpire = DateTime.UtcNow;

    private static readonly int[] BwChoices = { 500, 1000, 1500, 2000, 3000, 4000, 5000, 7500, 10000, 15000, 20000 };

    public MainForm()
    {
        _s = AppSettings.Load();
        try { Directory.CreateDirectory(Path.GetDirectoryName(MasterDb.DefaultPath)!); } catch { }
        _spots = new SpotManager(() => _radio, () => _s, _telnet);
        _radio = CreateRadio();
        _master = MasterDb.LoadDefault(_s.MasterFile);
        var ver = typeof(MainForm).Assembly.GetName().Version ?? new Version(1, 0, 0);
        Text = $"JNR_SKM V{ver.Major}.{ver.Minor}{(ver.Build > 0 ? "." + ver.Build : "")}  by IU4JNR  -  CW/RTTY Skimmer (TCI / SmartSDR)" +
               (AppSettings.Session > 1 ? L.F("  [sessione {0}]", AppSettings.Session) : "");
        BackColor = Color.FromArgb(16, 18, 24);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", _s.FontSize);
        MinimumSize = new Size(260, 300);
        KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        BuildUi();
        PlaceWindow();
        ApplySettings();
        WireEvents();

        _dspThread = new Thread(DspLoop) { IsBackground = true, Name = "JNR_SKM DSP", Priority = ThreadPriority.AboveNormal };
        _dspThread.Start();
        _timer.Tick += (_, _) => UiTick();
        _timer.Start();
        if (_s.AutoConnect) Connect();
        AutoUpdateMaster();
    }

    // ------------------------------------------------------------------ MASTER.DTA

    private void AutoUpdateMaster()
    {
        if (_s.MasterAutoUpdateDays <= 0) return;
        var path = _s.MasterFile;
        if (File.Exists(path) && (DateTime.Now - File.GetLastWriteTime(path)).TotalDays < _s.MasterAutoUpdateDays) return;
        _ = DownloadMaster(false);
    }

    private async System.Threading.Tasks.Task DownloadMaster(bool interactive)
    {
        try
        {
            _alerts.Enqueue(L.T("Download MASTER.DTA in corso…"));
            var db = await MasterDb.DownloadAsync(_s.MasterUrl, _s.MasterFile);
            _master = db;
            PushEngineConfig();
            _alerts.Enqueue(L.F("MASTER.DTA aggiornato: {0:N0} nominativi", db.Count));
        }
        catch (Exception ex)
        {
            _alerts.Enqueue(L.T("MASTER.DTA non scaricato: ") + ex.Message);
            if (interactive) MessageBox.Show(this, L.T("Download non riuscito:\n") + ex.Message, "MASTER.DTA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ------------------------------------------------------------------ UI

    private void BuildUi()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(2),
            BackColor = Color.FromArgb(24, 28, 36)
        };
        _cmbMode.Items.AddRange(new object[] { "CW", "RTTY", "CW+RTTY" });
        foreach (int bw in BwChoices) _cmbBw.Items.Add(bw >= 1000 ? $"{bw / 1000.0:0.#} kHz" : $"{bw} Hz");
        _cmbSrc.Items.AddRange(new object[] { "TCI", "Flex" });
        foreach (Control c in new Control[] { _cmbSrc, _cmbMode, _cmbBw, _numThr })
        {
            c.BackColor = Color.FromArgb(34, 38, 48); c.ForeColor = Color.Gainsboro;
        }
        foreach (var b in new[] { _btnClear, _btnSettings, _btnConnect, _btnNew })
        {
            b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(40, 46, 60); b.ForeColor = Color.Gainsboro;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 100);
        }
        var tip = new ToolTip();
        tip.SetToolTip(_cmbMode, L.T("Modo di decodifica"));
        tip.SetToolTip(_cmbSrc, L.T("Sorgente IQ: TCI (SunSDR2/ExpertSDR3) o SmartSDR (FlexRadio DAX IQ)"));
        tip.SetToolTip(_cmbBw, L.T("Larghezza finestra di decodifica in split (da VFO A + offset)"));
        tip.SetToolTip(_numThr, L.T("Soglia di rilevamento (dB sopra il rumore)"));
        tip.SetToolTip(_lblSplit, L.T("Stato split letto dalla radio"));
        tip.SetToolTip(_btnSettings, L.T("Impostazioni"));
        tip.SetToolTip(_btnNew, L.T("Apri una nuova sessione (impostazioni separate)"));
        tip.SetToolTip(_btnClear, L.T("Cancella le stazioni decodificate"));

        bar.Controls.Add(_lblConn);
        bar.Controls.Add(_cmbSrc);
        bar.Controls.Add(_btnConnect);
        bar.Controls.Add(_cmbMode);
        bar.Controls.Add(_lblSplit);
        bar.Controls.Add(_cmbBw);
        bar.Controls.Add(new Label { Text = "dB", AutoSize = true, Margin = new Padding(3, 6, 0, 3) });
        bar.Controls.Add(_numThr);
        bar.Controls.Add(_btnClear);
        bar.Controls.Add(_chkTop);
        bar.Controls.Add(_btnSettings);
        bar.Controls.Add(_btnNew);

        _lblInfo.BackColor = Color.FromArgb(20, 22, 30);
        _lblInfo.ForeColor = Color.FromArgb(200, 205, 220);
        _lblAlert.BackColor = Color.FromArgb(20, 22, 30);
        _lblAlert.ForeColor = Color.White;
        _lblAlert.Font = new Font(Font, FontStyle.Bold);

        Controls.Add(_map);
        Controls.Add(_lblAlert);
        Controls.Add(_lblInfo);
        Controls.Add(bar);
    }

    private void PlaceWindow()
    {
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
        var def = DefaultBounds(wa);
        Rectangle r = def;
        if (_s.WinW > 0 && _s.WinH > 0 && _s.WinX != int.MinValue)
        {
            var saved = new Rectangle(_s.WinX, _s.WinY, _s.WinW, _s.WinH);
            foreach (var scr in Screen.AllScreens)
                if (scr.WorkingArea.IntersectsWith(saved)) { r = saved; break; }
        }
        Bounds = r;
    }

    private void ResetWindowSize()
    {
        var scr = Screen.FromControl(this).WorkingArea;
        WindowState = FormWindowState.Normal;
        Bounds = DefaultBounds(scr);
    }

    /// <summary>Full height, 1/4 width; session 1 on the right edge, the next sessions side by side to its left.</summary>
    private static Rectangle DefaultBounds(Rectangle wa)
    {
        int w = wa.Width / 4;
        int slot = (AppSettings.Session - 1) % 4;
        return new Rectangle(wa.Right - w * (slot + 1), wa.Top, w, wa.Height);
    }

    private static void OpenNewSession()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "JNR_SKM"); }
    }

    private void ApplySettings()
    {
        _cmbSrc.SelectedIndex = _s.Source == "Flex" ? 1 : 0;
        _cmbMode.SelectedIndex = _s.Mode switch { "Rtty" => 1, "Both" => 2, _ => 0 };
        int bwIdx = Array.IndexOf(BwChoices, _s.SplitBwHz);
        _cmbBw.SelectedIndex = bwIdx >= 0 ? bwIdx : 3;
        _numThr.Value = (decimal)Math.Clamp(_s.ThresholdDb, 3, 30);
        _chkTop.Checked = _s.AlwaysOnTop;
        TopMost = _s.AlwaysOnTop;
        Font = new Font("Segoe UI", _s.FontSize);
        _map.Font = new Font("Consolas", _s.FontSize);
        _map.CwColor = Color.FromArgb(_s.ColorCw);
        _map.RttyColor = Color.FromArgb(_s.ColorRtty);
        _map.FiveNnColor = Color.FromArgb(_s.Color5nn);
        _map.FiveNnHoldSec = _s.FiveNnHoldSec;
        PushEngineConfig();

        // telnet server
        if (!_s.TelnetEnabled) { _telnet.Stop(); _telnetPortRunning = -1; }
        else if (_telnetPortRunning != _s.TelnetPort || _telnetRemoteRunning != _s.TelnetAllowRemote || !_telnet.Running)
        {
            _telnet.Start(_s.TelnetPort, _s.TelnetAllowRemote);
            _telnetPortRunning = _s.TelnetPort;
            _telnetRemoteRunning = _s.TelnetAllowRemote;
            if (!_telnet.Running) _alerts.Enqueue(L.F("Telnet porta {0}: {1}", _s.TelnetPort, _telnet.LastError));
        }
    }

    private void PushEngineConfig()
    {
        _eng.Mode = _s.Mode switch { "Rtty" => DecodeMode.Rtty, "Both" => DecodeMode.Both, _ => DecodeMode.Cw };
        _eng.SplitBwHz = _s.SplitBwHz;
        _eng.SplitOffsetHz = _s.SplitOffsetHz;
        _eng.SpanHz = _s.SpanHz;
        _eng.ThresholdDb = _s.ThresholdDb;
        _eng.MaxChannels = _s.MaxChannels;
        _eng.LingerSec = _s.LingerSec;
        _eng.RttyReverse = _s.RttyReverse;
        _eng.CallRepeats = _s.CallRepeats;
        _eng.DuplicateCallHz = _s.DuplicateCallHz;
        _eng.CwBandwidthHz = _s.CwBandwidthHz;
        _eng.RttyBandwidthHz = _s.RttyBandwidthHz;
        _eng.MinSnrDb = _s.MinSnrDb;
        _eng.GhostFilter = _s.GhostFilter;
        _eng.UseBandLimits = _s.UseBandLimits;
        _eng.CwSegments = AppSettings.ParseSegments(_s.CwSegments);
        _eng.RttySegments = AppSettings.ParseSegments(_s.RttySegments);
        var m = _master;
        _eng.IsKnownCall = _s.UseMaster && m != null ? m.Contains : null;
        _eng.OnlyKnownCalls = _s.OnlyMasterCalls;
    }

    private void WireEvents()
    {
        _cmbSrc.SelectedIndexChanged += (_, _) =>
        {
            string src = _cmbSrc.SelectedIndex == 1 ? "Flex" : "Tci";
            if (src == _s.Source) return;
            _s.Source = src;
            _s.Save();
            SwitchRadio();
        };
        _cmbMode.SelectedIndexChanged += (_, _) =>
        {
            _s.Mode = _cmbMode.SelectedIndex switch { 1 => "Rtty", 2 => "Both", _ => "Cw" };
            PushEngineConfig();
        };
        _cmbBw.SelectedIndexChanged += (_, _) =>
        {
            if (_cmbBw.SelectedIndex >= 0) _s.SplitBwHz = BwChoices[_cmbBw.SelectedIndex];
            PushEngineConfig();
        };
        _numThr.ValueChanged += (_, _) => { _s.ThresholdDb = (double)_numThr.Value; PushEngineConfig(); };
        _chkTop.CheckedChanged += (_, _) => { _s.AlwaysOnTop = _chkTop.Checked; TopMost = _chkTop.Checked; };
        _btnClear.Click += (_, _) => { _eng.Clear(); _spots.DeleteAll(); };
        _btnConnect.Click += (_, _) => { if (_radio.IsConnected) Disconnect(); else Connect(); };
        _btnSettings.Click += (_, _) => OpenSettings();
        _btnNew.Click += (_, _) => OpenNewSession();

        var menu = new ContextMenuStrip();
        menu.Items.Add(L.T("Impostazioni…"), null, (_, _) => OpenSettings());
        menu.Items.Add(L.T("Apri nuova sessione"), null, (_, _) => OpenNewSession());
        menu.Items.Add(L.T("Ripristina dimensioni (1/4 schermo, altezza piena)"), null, (_, _) => ResetWindowSize());
        menu.Items.Add(L.T("Cancella stazioni e spot"), null, (_, _) => { _eng.Clear(); _spots.DeleteAll(); });
        menu.Items.Add(L.T("Scarica / aggiorna MASTER.DTA"), null, async (_, _) => await DownloadMaster(true));
        menu.Items.Add(L.T("Apri log SmartSDR"), null, (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(FlexRadio.LogPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "JNR_SKM"); }
        });
        _map.ContextMenuStrip = menu;

        _map.ChannelClicked += v =>
        {
            if (!_radio.IsConnected) return;
            _radio.Tune(_eng.Split ? 1 : 0, v.FreqHz);
        };
        _map.WheelSteps += step =>
        {
            if (_eng.Split)
            {
                int i = Math.Clamp(_cmbBw.SelectedIndex - step, 0, BwChoices.Length - 1);
                _cmbBw.SelectedIndex = i;
            }
            else
            {
                // wheel up = zoom in (smaller span); index 0 means whole band (widest)
                int[] order = { 2000, 3000, 5000, 10000, 20000, 40000, 0 };
                int pos = Array.IndexOf(order, _s.SpanHz);
                if (pos < 0) pos = order.Length - 1;
                pos = Math.Clamp(pos - step, 0, order.Length - 1);
                _s.SpanHz = order[pos];
                PushEngineConfig();
            }
        };


        _eng.Spectrum += f =>
        {
            if (_specQueue.Count < 20) _specQueue.Enqueue(f);
        };
        _eng.CallsignFound += ch =>
        {
            bool five = _eng.Now - ch.FiveNnAt < _s.FiveNnHoldSec;
            string tail = ch.Text.Length > 60 ? ch.Text.ToString(ch.Text.Length - 60, 60) : ch.Text.ToString();
            bool cq = tail.Contains("CQ") || tail.Contains("TEST");
            _spots.Spot(ch.Callsign!, ch.FreqHz, ch.Mode, five, ch.SnrDb, ch.Wpm, cq);
        };
        _eng.FiveNnFound += ch =>
        {
            string label = ch.Callsign ?? "5NN";
            _spots.Spot(label, ch.FreqHz, ch.Mode, true, ch.SnrDb, ch.Wpm);
            _alerts.Enqueue($"5NN  {ch.FreqHz / 1000.0:F2}  {ch.Callsign ?? ""}".Trim());
        };

        FormClosing += (_, _) => Shutdown();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { _eng.Clear(); _spots.DeleteAll(); }
        };
    }

    private void OpenSettings()
    {
        using var f = new SettingsForm(_s, () => _master);
        bool top = TopMost;
        TopMost = false;
        var res = f.ShowDialog(this);
        if (f.NewMaster != null) _master = f.NewMaster;
        if (res == DialogResult.OK)
        {
            var old = _s;
            _s = f.Result;
            _s.WinX = old.WinX; _s.WinY = old.WinY; _s.WinW = old.WinW; _s.WinH = old.WinH;
            bool sourceChanged = old.Source != _s.Source;
            bool reconnect = sourceChanged || old.Host != _s.Host || old.Port != _s.Port || old.Receiver != _s.Receiver ||
                             old.IqSampleRate != _s.IqSampleRate || old.SwapIq != _s.SwapIq || old.FlexHost != _s.FlexHost ||
                             old.FlexPort != _s.FlexPort || old.FlexUdpPort != _s.FlexUdpPort || old.FlexDaxIqChannel != _s.FlexDaxIqChannel;
            ApplySettings();
            _s.Save();
            if (reconnect) SwitchRadio();
        }
        PushEngineConfig();
        TopMost = _s.AlwaysOnTop && top;
    }

    // ------------------------------------------------------------------ radio source

    private IRadioSource CreateRadio()
    {
        IRadioSource r = _s.Source == "Flex" ? new FlexRadio(() => _s) : new TciRadio(() => _s);
        r.ConnectionChanged += OnRadioConnection;
        r.IqReceived += OnRadioIq;
        return r;
    }

    private void SwitchRadio()
    {
        bool wasUp = _radio.IsConnected || _s.AutoConnect;
        Disconnect();
        _radio.ConnectionChanged -= OnRadioConnection;
        _radio.IqReceived -= OnRadioIq;
        _radio.Dispose();
        _eng.Clear();
        _radio = CreateRadio();
        if (wasUp) Connect();
    }

    private void OnRadioConnection(bool up)
    {
        if (!up) _spots.Forget();
    }

    private void OnRadioIq(float[] iq, int n, int fs)
    {
        var r = _radio;
        _eng.DdsHz = r.DdsHz; _eng.VfoAHz = r.VfoAHz; _eng.VfoBHz = r.VfoBHz; _eng.Split = r.Split;
        Interlocked.Increment(ref _iqBlocks);
        try { if (!_iqQueue.TryAdd((iq, n, fs))) Interlocked.Increment(ref _dspDrops); } catch (InvalidOperationException) { }
    }

    private void Connect() => _radio.Start();

    private void Disconnect()
    {
        if (_radio.IsConnected)
        {
            _spots.DeleteAll();
            _radio.Flush();
        }
        _radio.Stop();
    }

    // ------------------------------------------------------------------ DSP thread

    private void DspLoop()
    {
        while (_running)
        {
            try
            {
                if (_iqQueue.TryTake(out var item, 200))
                    _eng.ProcessIq(item.iq, item.n, item.fs);
            }
            catch (Exception ex)
            {
                _alerts.Enqueue(L.T("Errore DSP: ") + ex.Message);
            }
        }
    }

    // ------------------------------------------------------------------ periodic UI update

    private void UiTick()
    {
        var radio = _radio;
        bool up = radio.IsConnected;
        bool iqOn = radio.IqRunning;
        _eng.DdsHz = radio.DdsHz; _eng.VfoAHz = radio.VfoAHz; _eng.VfoBHz = radio.VfoBHz; _eng.Split = radio.Split;
        _lblConn.Text = "● " + radio.Kind + (up && iqOn ? " IQ" : "");
        _lblConn.ForeColor = up ? (iqOn ? Color.LimeGreen : Color.Gold) : Color.IndianRed;
        _btnConnect.Text = up ? L.T("Disconnetti") : L.T("Connetti");

        bool split = _eng.Split;
        _lblSplit.Text = split ? "SPLIT ON" : "SPLIT OFF";
        _lblSplit.BackColor = split ? Color.FromArgb(160, 40, 30) : Color.FromArgb(40, 44, 54);
        _lblSplit.ForeColor = split ? Color.White : Color.Gray;
        _cmbBw.Enabled = split;

        var (lo, hi) = _eng.GetDecodeRange();
        if (_eng.DdsHz <= 0)
        {
            lo = 0; hi = 0;
        }
        _map.Lo = lo; _map.Hi = hi > lo ? hi : lo + 1;
        _map.VfoA = _eng.VfoAHz; _map.VfoB = _eng.VfoBHz; _map.Split = split;

        _spots.UpdateMarkers(split && _eng.DdsHz > 0, lo, hi);
        while (_specQueue.TryDequeue(out var fr)) _map.AddSpectrum(fr);
        var snap = _eng.Snapshot();
        _map.Channels = snap;
        string hint = radio.Kind == "Flex"
            ? L.F("Avviare SmartSDR e assegnare DAX IQ {0} al panadapter.", _s.FlexDaxIqChannel)
            : L.T("Avviare ExpertSDR3 e abilitare TCI.");
        _map.Message = !up
            ? $"{L.T("Non connesso a")} {radio.Kind} {(radio.Endpoint.Length > 0 ? radio.Endpoint : "")}\n{radio.LastError}\n{hint}"
            : !iqOn ? $"{L.T("Connesso, in attesa del flusso IQ…")}\n{radio.LastError}\n{radio.Diagnostics}\n{hint}" +
                      (radio.Kind == "Flex" ? $"\nLog: {FlexRadio.LogPath}" : "")
            : L.T("In ascolto…");

        string F(double f) => f > 0 ? (f / 1000.0).ToString("F2", CultureInfo.InvariantCulture) : "---";
        string win = hi > lo ? $"{F(lo)}–{F(hi)}" : "---";
        string mode = split ? $"split +{_s.SplitOffsetHz} Hz" : (_s.SpanHz > 0 ? $"±{_s.SpanHz / 2000.0:0.#} kHz" : L.T("banda IQ"));
        _lblInfo.Text = $"A {F(_eng.VfoAHz)}  B {F(_eng.VfoBHz)}  |  {win} ({mode})  {(radio.DeviceName.Length > 0 ? "| " + radio.DeviceName : "")}";

        while (_alerts.TryDequeue(out var msg))
        {
            _lblAlert.Text = msg;
            _alertIs5nn = msg.StartsWith("5NN");
            _alertUntil = DateTime.UtcNow.AddSeconds(_alertIs5nn ? Math.Max(3, _s.FiveNnHoldSec) : 6);
            if (_s.Beep5nn && msg.StartsWith("5NN")) System.Media.SystemSounds.Exclamation.Play();
        }
        if (DateTime.UtcNow < _alertUntil)
        {
            bool blink = (Environment.TickCount / 350) % 2 == 0;
            _lblAlert.BackColor = !_alertIs5nn ? Color.FromArgb(40, 60, 90)
                : blink ? Color.FromArgb(_s.Color5nn) : Color.FromArgb(90, 20, 20);
        }
        else
        {
            _lblAlert.BackColor = Color.FromArgb(20, 22, 30);
            int visible = 0;
            foreach (var c in snap) if (c.Visible) visible++;
            string tel = _telnet.Running ? $"Telnet :{_telnet.Port} ({_telnet.ClientCount})" : "Telnet off";
            string mst = _master != null ? $"MASTER {_master.Count / 1000}k" : "no MASTER";
            string warn = Interlocked.Read(ref _dspDrops) > 0 ? L.T(" · ⚠ PC lento: usare 48 kHz o meno canali") : "";
            string lost = radio is FlexRadio fx ? $" · {fx.LostPackets} {L.T("persi")}" : "";
            _lblAlert.Text = $"{visible} {L.T("stazioni")} · {radio.IqLevel}{lost} · {tel} · {mst}{warn}";
        }

        if ((DateTime.UtcNow - _lastExpire).TotalSeconds >= 2)
        {
            _lastExpire = DateTime.UtcNow;
            // stations still transmitting keep their spot alive
            foreach (var c in snap)
            {
                if (c.LastCharAgo > 5) continue;
                if (c.Callsign != null)
                {
                    if (_spots.Has(c.Callsign)) _spots.Touch(c.Callsign, c.FreqHz);
                    else if (c.Visible) _spots.Spot(c.Callsign, c.FreqHz, c.Mode, c.FiveNnAgo < _s.FiveNnHoldSec, c.SnrDb, c.Wpm);   // back on the air
                }
                _spots.Touch("5NN", c.FreqHz);
            }
            _spots.Expire();
        }
        _map.Invalidate();
    }

    // ------------------------------------------------------------------ shutdown

    private void Shutdown()
    {
        _timer.Stop();
        if (WindowState == FormWindowState.Normal)
        {
            _s.WinX = Left; _s.WinY = Top; _s.WinW = Width; _s.WinH = Height;
        }
        else
        {
            var rb = RestoreBounds;
            _s.WinX = rb.Left; _s.WinY = rb.Top; _s.WinW = rb.Width; _s.WinH = rb.Height;
        }
        _s.Save();
        Disconnect();
        _telnet.Stop();
        _running = false;
        _iqQueue.CompleteAdding();
    }
}
