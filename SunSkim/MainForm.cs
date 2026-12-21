using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

public sealed class MainForm : Form
{
    private AppSettings _s;
    private readonly TciClient _tci = new();
    private readonly SkimmerEngine _eng = new();
    private readonly SpotManager _spots;
    private readonly BlockingCollection<(float[] iq, int n, int fs)> _iqQueue = new(boundedCapacity: 200);
    private readonly ConcurrentQueue<SpectrumFrame> _specQueue = new();
    private readonly ConcurrentQueue<string> _alerts = new();
    private Thread? _dspThread;
    private volatile bool _running = true;
    private volatile bool _iqStarted;
    private DateTime _connectedAt;
    private string _device = "";
    private long _iqBlocks;
    private int _rx;

    private readonly BandMapPanel _map = new() { Dock = DockStyle.Fill };
    private readonly Label _lblConn = new() { AutoSize = true, Text = "● TCI", Margin = new Padding(3, 6, 6, 3) };
    private readonly Label _lblSplit = new() { AutoSize = true, Text = "SPLIT OFF", Margin = new Padding(3, 6, 6, 3), Padding = new Padding(3, 0, 3, 0) };
    private readonly ComboBox _cmbMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly ComboBox _cmbBw = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly NumericUpDown _numThr = new() { Minimum = 3, Maximum = 30, DecimalPlaces = 0, Width = 46, Value = 10 };
    private readonly CheckBox _chkTop = new() { Text = "In primo piano", AutoSize = true, Margin = new Padding(3, 5, 3, 3) };
    private readonly Button _btnClear = new() { Text = "Pulisci", AutoSize = true };
    private readonly Button _btnSettings = new() { Text = "⚙", Width = 30 };
    private readonly Button _btnConnect = new() { Text = "Connetti", AutoSize = true };
    private readonly Label _lblInfo = new() { Dock = DockStyle.Top, Height = 20, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0) };
    private readonly Label _lblAlert = new() { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleCenter, Text = "" };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private DateTime _alertUntil = DateTime.MinValue;
    private DateTime _lastExpire = DateTime.UtcNow;

    private static readonly int[] BwChoices = { 500, 1000, 1500, 2000, 3000, 4000, 5000, 7500, 10000, 15000, 20000 };

    public MainForm()
    {
        _s = AppSettings.Load();
        _spots = new SpotManager(_tci, () => _s);
        Text = "SunSkim - CW/RTTY Skimmer TCI";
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

        _dspThread = new Thread(DspLoop) { IsBackground = true, Name = "SunSkim DSP", Priority = ThreadPriority.AboveNormal };
        _dspThread.Start();
        _timer.Tick += (_, _) => UiTick();
        _timer.Start();
        if (_s.AutoConnect) Connect();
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
        foreach (Control c in new Control[] { _cmbMode, _cmbBw, _numThr })
        {
            c.BackColor = Color.FromArgb(34, 38, 48); c.ForeColor = Color.Gainsboro;
        }
        foreach (var b in new[] { _btnClear, _btnSettings, _btnConnect })
        {
            b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(40, 46, 60); b.ForeColor = Color.Gainsboro;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 100);
        }
        var tip = new ToolTip();
        tip.SetToolTip(_cmbMode, "Modo di decodifica");
        tip.SetToolTip(_cmbBw, "Larghezza finestra di decodifica in split (da VFO A + offset)");
        tip.SetToolTip(_numThr, "Soglia di rilevamento (dB sopra il rumore)");
        tip.SetToolTip(_lblSplit, "Stato split letto dal SunSDR2");
        tip.SetToolTip(_btnSettings, "Impostazioni");
        tip.SetToolTip(_btnClear, "Cancella le stazioni decodificate");

        bar.Controls.Add(_lblConn);
        bar.Controls.Add(_btnConnect);
        bar.Controls.Add(_cmbMode);
        bar.Controls.Add(_lblSplit);
        bar.Controls.Add(_cmbBw);
        bar.Controls.Add(new Label { Text = "dB", AutoSize = true, Margin = new Padding(3, 6, 0, 3) });
        bar.Controls.Add(_numThr);
        bar.Controls.Add(_btnClear);
        bar.Controls.Add(_chkTop);
        bar.Controls.Add(_btnSettings);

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
        var def = new Rectangle(wa.Right - wa.Width / 4, wa.Top, wa.Width / 4, wa.Height);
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
        Bounds = new Rectangle(scr.Right - scr.Width / 4, scr.Top, scr.Width / 4, scr.Height);
    }

    private void ApplySettings()
    {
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
        _tci.SwapIq = _s.SwapIq;
        _rx = _s.Receiver;
        PushEngineConfig();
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
    }

    private void WireEvents()
    {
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
        _btnConnect.Click += (_, _) => { if (_tci.IsConnected) Disconnect(); else Connect(); };
        _btnSettings.Click += (_, _) => OpenSettings();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Impostazioni…", null, (_, _) => OpenSettings());
        menu.Items.Add("Ripristina dimensioni (1/4 schermo, altezza piena)", null, (_, _) => ResetWindowSize());
        menu.Items.Add("Cancella stazioni e spot", null, (_, _) => { _eng.Clear(); _spots.DeleteAll(); });
        _map.ContextMenuStrip = menu;

        _map.ChannelClicked += v =>
        {
            if (!_tci.IsConnected) return;
            int chan = _eng.Split ? 1 : 0;
            _tci.Send(string.Format(CultureInfo.InvariantCulture, "vfo:{0},{1},{2};", _rx, chan, (long)Math.Round(v.FreqHz)));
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

        _tci.ConnectionChanged += up =>
        {
            _iqStarted = false;
            if (up) _connectedAt = DateTime.UtcNow;
            else _spots.Forget();
        };
        _tci.CommandReceived += OnTciCommand;
        _tci.IqReceived += (iq, n, fs, rx) =>
        {
            if (rx != _rx) return;
            _iqStarted = true;
            Interlocked.Increment(ref _iqBlocks);
            try { _iqQueue.TryAdd((iq, n, fs)); } catch (InvalidOperationException) { }
        };

        _eng.Spectrum += f =>
        {
            if (_specQueue.Count < 20) _specQueue.Enqueue(f);
        };
        _eng.CallsignFound += ch =>
        {
            bool five = _eng.Now - ch.FiveNnAt < _s.FiveNnHoldSec;
            _spots.Spot(ch.Callsign!, ch.FreqHz, ch.Mode, five, ch.SnrDb, ch.Wpm);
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
        using var f = new SettingsForm(_s);
        bool top = TopMost;
        TopMost = false;
        if (f.ShowDialog(this) == DialogResult.OK)
        {
            var old = _s;
            _s = f.Result;
            _s.WinX = old.WinX; _s.WinY = old.WinY; _s.WinW = old.WinW; _s.WinH = old.WinH;
            bool reconnect = old.Host != _s.Host || old.Port != _s.Port || old.Receiver != _s.Receiver || old.IqSampleRate != _s.IqSampleRate;
            ApplySettings();
            _s.Save();
            if (reconnect && _tci.IsConnected) { Disconnect(); Connect(); }
        }
        TopMost = _s.AlwaysOnTop && top;
    }

    // ------------------------------------------------------------------ TCI

    private void Connect()
    {
        _iqStarted = false;
        _tci.Start(_s.Host, _s.Port);
    }

    private void Disconnect()
    {
        if (_tci.IsConnected)
        {
            _spots.DeleteAll();
            _tci.Send($"iq_stop:{_rx};");
            _tci.Flush();
        }
        _tci.Stop();
    }

    private void StartIq()
    {
        _tci.Send($"iq_samplerate:{_s.IqSampleRate};");
        _tci.Send($"iq_start:{_rx};");
    }

    private void OnTciCommand(string name, string[] a)
    {
        switch (name)
        {
            case "device":
            case "protocol":
                if (a.Length > 0) _device = name == "device" ? a[0] : (_device.Length == 0 ? string.Join(" ", a) : _device);
                break;
            case "dds":
                if (a.Length >= 2 && TciClient.ParseI(a[0]) == _rx) _eng.DdsHz = TciClient.ParseD(a[1]);
                break;
            case "vfo":
                if (a.Length >= 3 && TciClient.ParseI(a[0]) == _rx)
                {
                    int ch = TciClient.ParseI(a[1]);
                    double f = TciClient.ParseD(a[2]);
                    if (ch == 0) _eng.VfoAHz = f; else if (ch == 1) _eng.VfoBHz = f;
                }
                break;
            case "split_enable":
                if (a.Length >= 2 && TciClient.ParseI(a[0]) == _rx) _eng.Split = TciClient.ParseB(a[1]);
                break;
            case "ready":
                StartIq();
                _tci.Send($"split_enable:{_rx};");  // query current state
                break;
        }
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
                _alerts.Enqueue("Errore DSP: " + ex.Message);
            }
        }
    }

    // ------------------------------------------------------------------ periodic UI update

    private void UiTick()
    {
        // start IQ even if the server never sent "ready;" (older TCI versions)
        if (_tci.IsConnected && !_iqStarted && (DateTime.UtcNow - _connectedAt).TotalSeconds > 3)
        {
            _connectedAt = DateTime.UtcNow;
            StartIq();
        }

        bool up = _tci.IsConnected;
        _lblConn.Text = up ? (_iqStarted ? "● TCI IQ" : "● TCI") : "● TCI";
        _lblConn.ForeColor = up ? (_iqStarted ? Color.LimeGreen : Color.Gold) : Color.IndianRed;
        _btnConnect.Text = up ? "Disconnetti" : "Connetti";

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

        while (_specQueue.TryDequeue(out var fr)) _map.AddSpectrum(fr);
        var snap = _eng.Snapshot();
        _map.Channels = snap;
        _map.Message = !up
            ? $"Non connesso a TCI {_s.Host}:{_s.Port}\n{_tci.LastError}\nAvviare ExpertSDR3 e abilitare TCI."
            : !_iqStarted ? "Connesso, in attesa del flusso IQ…" : "In ascolto…";

        string F(double f) => f > 0 ? (f / 1000.0).ToString("F2", CultureInfo.InvariantCulture) : "---";
        string win = hi > lo ? $"{F(lo)}–{F(hi)}" : "---";
        string mode = split ? $"split +{_s.SplitOffsetHz} Hz" : (_s.SpanHz > 0 ? $"±{_s.SpanHz / 2000.0:0.#} kHz" : "banda IQ");
        _lblInfo.Text = $"A {F(_eng.VfoAHz)}  B {F(_eng.VfoBHz)}  |  {win} ({mode})  {(_device.Length > 0 ? "| " + _device : "")}";

        while (_alerts.TryDequeue(out var msg))
        {
            _lblAlert.Text = msg;
            _alertUntil = DateTime.UtcNow.AddSeconds(Math.Max(3, _s.FiveNnHoldSec));
            if (_s.Beep5nn && msg.StartsWith("5NN")) System.Media.SystemSounds.Exclamation.Play();
        }
        if (DateTime.UtcNow < _alertUntil)
        {
            bool blink = (Environment.TickCount / 350) % 2 == 0;
            _lblAlert.BackColor = blink ? Color.FromArgb(_s.Color5nn) : Color.FromArgb(90, 20, 20);
        }
        else
        {
            _lblAlert.BackColor = Color.FromArgb(20, 22, 30);
            _lblAlert.Text = $"{snap.Count} segnali  ·  clic su una stazione = sintonizza {(split ? "VFO B" : "VFO A")}";
        }

        if ((DateTime.UtcNow - _lastExpire).TotalSeconds > 10)
        {
            _lastExpire = DateTime.UtcNow;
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
        _running = false;
        _iqQueue.CompleteAdding();
    }
}
