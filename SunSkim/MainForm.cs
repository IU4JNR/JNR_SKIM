using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

public sealed class MainForm : Form
{
    private AppSettings _s;
    private IRadioSource _radio = null!;
    private readonly Dictionary<string, SliceWindow> _sliceWins = new();
    private bool _sliceDirty;
    private DateTime _sliceSaved = DateTime.MinValue;
    private readonly SkimmerEngine _eng = new();
    private readonly SpotManager _spots;
    private readonly HamAlert _ham;
    private readonly TelnetServer _telnet = new();
    private volatile MasterDb? _master;
    private volatile CtyDb? _cty;
    private volatile Func<string, bool>? _callAllowed;          // country filter, null = off
    private readonly ClusterClient _cluster = new();
    private double _viewVfoA;
    private double? _viewCenter;                                 // waterfall centred on a clicked spot (null = follow the decode window)
    private string _clusterKey = "";
    private UpdateChecker.Release? _release;
    private bool _updating;
    private readonly System.Windows.Forms.Timer _checkTimer = new() { Interval = 12 * 3600 * 1000 };
    private readonly Button _btnUpdate = new() { AutoSize = true, Visible = false };
    private int _telnetPortRunning = -1;
    private bool _telnetRemoteRunning;
    private readonly BlockingCollection<(float[] iq, int n, int fs)> _iqQueue = new(boundedCapacity: 1000);
    private long _dspDrops;
    private readonly ConcurrentQueue<SpectrumFrame> _specQueue = new();
    private readonly ConcurrentQueue<string> _alerts = new();
    private Thread? _dspThread;
    private volatile bool _running = true;
    private long _iqBlocks;

    private readonly WaterfallPanel _map = new() { Dock = DockStyle.Fill };
    private FlowLayoutPanel _bar = null!;
    private DateTime _barHideAt = DateTime.MinValue;
    private readonly Label _lblConn = new() { AutoSize = true, Text = "● TCI", Margin = new Padding(3, 6, 6, 3) };
    private readonly Label _lblCluster = new() { AutoSize = true, Text = "● Cluster", Margin = new Padding(3, 6, 6, 3), Visible = false };
    private readonly Label _lblCty = new() { AutoSize = true, Text = "CTY FLT ON", Margin = new Padding(3, 6, 6, 3), Padding = new Padding(3, 0, 3, 0),
                                             BackColor = Color.FromArgb(20, 90, 140), ForeColor = Color.White, Visible = false };
    private readonly Label _lblSplit = new() { AutoSize = true, Text = "SPLIT OFF", Margin = new Padding(3, 6, 6, 3), Padding = new Padding(3, 0, 3, 0) };
    private readonly ComboBox _cmbSrc = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 62 };
    private readonly ComboBox _cmbMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly ComboBox _cmbBw = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly NumericUpDown _numThr = new() { Minimum = 3, Maximum = 30, DecimalPlaces = 0, Width = 46, Value = 10 };
    private readonly CheckBox _chkTop = new() { Text = L.T("In primo piano"), AutoSize = true, Margin = new Padding(3, 5, 3, 3) };
    private readonly Button _btnClear = new() { Text = L.T("Pulisci"), AutoSize = true };
    private readonly Button _btnSettings = new() { Text = "⚙", Width = 30 };
    private readonly Button _btnNew = new() { Text = "+", Width = 30 };
    private readonly Button _btnHelp = new() { Text = "?", Width = 30 };
    private readonly Button _btnConnect = new() { Text = L.T("Connetti"), AutoSize = true };
    private string _alertText = "";
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private DateTime _alertUntil = DateTime.MinValue;
    private bool _alertIs5nn;
    private DateTime _lastExpire = DateTime.UtcNow;
    /// <summary>Last engine snapshot (UI thread), used to see whether another channel still carries a call.</summary>
    private volatile List<ChannelView> _lastSnap = new();
    private readonly FiveNnTrail _trail = new();


    private static readonly int[] BwChoices = { 500, 1000, 1500, 2000, 3000, 4000, 5000, 7500, 10000, 15000, 20000 };

    public MainForm()
    {
        _s = AppSettings.Load();
        try { Directory.CreateDirectory(Path.GetDirectoryName(MasterDb.DefaultPath)!); } catch { }
        _spots = new SpotManager(() => _radio, () => _s, _telnet);
        _ham = new HamAlert(() => _s);
        _radio = CreateRadio();
        _master = MasterDb.LoadDefault(_s.MasterFile);
        _cty = CtyDb.LoadDefault(CtyDb.DefaultPath);
        Text = $"JNR_SKM V{AppVersion()}  by IU4JNR  -  CW/RTTY Skimmer (TCI / SmartSDR)" +
               (AppSettings.Session > 1 ? L.F("  [sessione {0}]", AppSettings.Session) : "");
        BackColor = Color.FromArgb(16, 18, 24);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", _s.FontSize);
        MinimumSize = new Size(480, 140);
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
        _cluster.SpotReceived += OnClusterSpot;
        _cluster.StatusChanged += st => { if (st != "on") _ham.Notify(HamAlertKind.Link, L.F("Cluster {0} scollegato", _cluster.Host), "cluster-down"); };
        _cluster.StatusChanged += st => _alerts.Enqueue(st == "on" ? L.F("Cluster {0} collegato", _cluster.Host) : L.F("Cluster {0} scollegato", _cluster.Host));
        _checkTimer.Tick += (_, _) => { _ = CheckDataFiles(); _ = CheckProgram(false); };
        _checkTimer.Start();
        _ = StartupChecks();
        // first start of a new version: what's new (session 1 only)
        Shown += (_, _) =>
        {
            if (AppSettings.Session != 1 || _s.LastSeenVersion == AppVersion()) return;
            _s.LastSeenVersion = AppVersion();
            try { _s.Save(); } catch { }
            BeginInvoke(new Action(ShowWhatsNew));
        };
    }

    private void ShowWhatsNew()
    {
        bool top = TopMost; TopMost = false;
        using (var f = new WhatsNewForm(AppVersion())) f.ShowDialog(this);
        TopMost = top;
    }

    private async System.Threading.Tasks.Task StartupChecks()
    {
        await System.Threading.Tasks.Task.Delay(8000);
        await CheckProgram(false);
        await CheckDataFiles();
    }

    /// <summary>"1.0", "1.0.2", or "1.1.0-beta1" from the informational version.</summary>
    internal static string AppVersion()
    {
        var asm = typeof(MainForm).Assembly;
        var info = (System.Reflection.AssemblyInformationalVersionAttribute?)Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
        string v = info?.InformationalVersion ?? "";
        int plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        if (v.Contains('-')) return v;
        var ver = asm.GetName().Version ?? new Version(1, 0, 0);
        return $"{ver.Major}.{ver.Minor}{(ver.Build > 0 ? "." + ver.Build : "")}";
    }

    // ------------------------------------------------------------------ MASTER.DTA

    /// <summary>
    /// MASTER.DTA and cty.dat: download when the server has a newer file (Last-Modified), or, when the
    /// server says nothing, when the local copy is older than the set number of days.
    /// </summary>
    private async System.Threading.Tasks.Task CheckDataFiles()
    {
        if (AppSettings.Session > 1) return;                  // one session is enough to keep the files fresh
        if (await NeedsUpdate(_s.MasterUrl, _s.MasterFile, _s.MasterAutoUpdateDays)) await DownloadMaster(false);
        if (await NeedsUpdate(_s.CtyUrl, CtyDb.DefaultPath, _s.CtyAutoUpdateDays, embedded: true)) await DownloadCty();
    }

    private async System.Threading.Tasks.Task<bool> NeedsUpdate(string url, string path, int days, bool embedded = false)
    {
        bool exists = File.Exists(path);
        if (!exists && embedded && days <= 0 && !_s.CheckDataUpdates) return false;
        if (_s.CheckDataUpdates)
        {
            var newer = await UpdateChecker.RemoteIsNewerAsync(url, path);
            if (newer != null) return newer.Value;
        }
        if (days <= 0) return false;
        return !exists || (DateTime.Now - File.GetLastWriteTime(path)).TotalDays >= days;
    }

    private async System.Threading.Tasks.Task DownloadCty()
    {
        try
        {
            var db = await CtyDb.DownloadAsync(_s.CtyUrl, CtyDb.DefaultPath);
            _cty = db;
            BeginInvoke(new Action(PushEngineConfig));
            _alerts.Enqueue(L.F("cty.dat aggiornato: versione {0}", db.Version));
        }
        catch (Exception ex) { _alerts.Enqueue(L.T("cty.dat non scaricato: ") + ex.Message); }
    }

    // ------------------------------------------------------------------ program update

    private async System.Threading.Tasks.Task CheckProgram(bool interactive)
    {
        if (!_s.CheckProgramUpdates && !interactive) return;
        try
        {
            var r = await UpdateChecker.LatestReleaseAsync();
            if (r != null && UpdateChecker.IsNewer(r.Version, AppVersion())) ShowUpdate(r);
        }
        catch { /* offline: try again later */ }
    }

    private void ShowUpdate(UpdateChecker.Release r)
    {
        if (InvokeRequired) { BeginInvoke(new Action(() => ShowUpdate(r))); return; }
        bool first = _release == null || _release.Version != r.Version;
        _release = r;
        _btnUpdate.Text = L.F("⬆ Aggiorna a V{0}", r.Display);
        _btnUpdate.Visible = true;
        if (first) { _alerts.Enqueue(L.F("Nuova versione JNR_SKM V{0} disponibile", r.Display)); ShowBar(8); }
    }

    private async void StartUpdate()
    {
        var r = _release;
        if (r == null || _updating) return;
        if (r.SetupUrl == null)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.PageUrl) { UseShellExecute = true }); } catch { }
            return;
        }
        bool top = TopMost; TopMost = false;
        var ok = MessageBox.Show(this, L.F("Scaricare e installare JNR_SKM V{0}?\n\nIl programma verrà chiuso e riaperto al termine dell'installazione.", r.Display),
                                 "JNR_SKM", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        TopMost = top;
        if (ok != DialogResult.OK) return;
        _updating = true;
        _btnUpdate.Enabled = false;
        try
        {
            var prog = new Progress<int>(pc => _btnUpdate.Text = L.F("Download {0}%", pc));
            string setup = await UpdateChecker.DownloadSetupAsync(r, prog);
            string lang = L.En ? "english" : "italian";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup,
                $"/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LANG={lang}") { UseShellExecute = true });
            Close();
        }
        catch (Exception ex)
        {
            _updating = false;
            _btnUpdate.Enabled = true;
            _btnUpdate.Text = L.F("⬆ Aggiorna a V{0}", r.Display);
            MessageBox.Show(this, L.T("Aggiornamento non riuscito:\n") + ex.Message, "JNR_SKM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ------------------------------------------------------------------ DX cluster

    private void OnClusterSpot(ClusterClient.ClusterSpot sp)
    {
        var s = _s;
        // remembered (whatever the filter) to name the DX station on VFO A
        lock (_clusterSpots)
        {
            _clusterSpots.Add((sp.Call, sp.FreqHz, DateTime.UtcNow));
            _clusterSpots.RemoveAll(x => (DateTime.UtcNow - x.t).TotalMinutes > 30);
            if (_clusterSpots.Count > 2000) _clusterSpots.RemoveRange(0, 500);
        }
        if (!s.TelnetEnabled || !_telnet.Running) return;
        var allowed = _callAllowed;
        if (s.ClusterUseCountryFilter && allowed != null && !allowed(sp.Call)) return;
        _telnet.Broadcast(TelnetServer.FormatSpot(sp.Spotter, sp.FreqHz, sp.Call, sp.Comment, sp.Utc));
    }

    private readonly ToolTip _tipBar = new();

    /// <summary>Opens the user guide in the browser, in the program's language (installed copy, else the built-in one).</summary>
    private void OpenHelp()
    {
        string name = L.En ? "help_en.html" : "help_it.html";
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "help", name);
            if (!File.Exists(path))
            {
                path = Path.Combine(Path.GetTempPath(), "JNR_SKM_" + name);
                using var src = typeof(MainForm).Assembly.GetManifestResourceStream(name);
                if (src == null) throw new FileNotFoundException(name);
                using var dst = File.Create(path);
                src.CopyTo(dst);
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { _alerts.Enqueue(L.T("Guida non disponibile: ") + ex.Message); }
    }
    private readonly List<(string call, double f, DateTime t)> _clusterSpots = new();

    /// <summary>Callsign of the DX station on VFO A: decoded there, otherwise the latest cluster spot on that frequency.</summary>
    private (string? call, bool fromCluster) DxStation(double vfoA)
    {
        var dec = _eng.DxCallsign;
        if (dec != null) return (dec, false);
        if (vfoA <= 0) return (null, false);
        lock (_clusterSpots)
        {
            for (int i = _clusterSpots.Count - 1; i >= 0; i--)
            {
                var x = _clusterSpots[i];
                if (Math.Abs(x.f - vfoA) <= 300 && (DateTime.UtcNow - x.t).TotalMinutes <= 30) return (x.call, true);
            }
        }
        return (null, false);
    }

    private (string text, Color color, string tip) ClusterIndicator()
    {
        var c = _cluster;
        string host = $"{_s.ClusterHost}:{_s.ClusterPort}";
        string last = c.LastSpotUtc == default ? L.T("nessuno") : $"{c.LastSpotUtc:HH:mm:ss}Z ({(DateTime.UtcNow - c.LastSpotUtc).TotalSeconds:0} s)";
        string info = L.F("Cluster {0}\nSpot ricevuti: {1}\nUltimo spot: {2}", host, c.SpotCount, last);
        switch (c.State)
        {
            case ClusterClient.LinkState.Online:
                // logged in but silent for a long time: probably a dead link
                bool quiet = (DateTime.UtcNow - (c.LastDataUtc > c.LastSpotUtc ? c.LastDataUtc : c.LastSpotUtc)).TotalMinutes > 5;
                return quiet ? ($"Cluster {c.SpotCount}", Color.Gold, info + L.T("\nNessun dato da oltre 5 minuti"))
                             : ($"Cluster {c.SpotCount}", Color.LimeGreen, L.T("Collegato") + "\n" + info);
            case ClusterClient.LinkState.Connecting:
                return ("Cluster …", Color.Gold, L.T("Collegamento in corso") + "\n" + info);
            case ClusterClient.LinkState.Error:
                return ("Cluster ERR", Color.IndianRed, L.T("Errore: ") + c.LastError + L.T("\nNuovo tentativo ogni 30 s") + "\n" + info);
            default:
                return ("Cluster off", Color.Gray, info);
        }
    }

        private void ApplyCluster()
    {
        // the external cluster is excluded while the RBN Aggregator output is on
        string key = _s.ClusterEnabled && !_s.RbnEnabled ? $"{_s.ClusterHost}|{_s.ClusterPort}|{_s.ClusterLogin}|{_s.ClusterCommands}" : "";
        if (key == _clusterKey) return;
        _clusterKey = key;
        if (key.Length == 0) _cluster.Stop();
        else _cluster.Start(_s.ClusterHost, _s.ClusterPort, _s.ClusterLogin.Length > 0 ? _s.ClusterLogin : "NOCALL", _s.ClusterCommands);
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
        // minimal toolbar that slides over the top of the waterfall and hides itself
        var bar = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(2),
            BackColor = Color.FromArgb(24, 28, 36), Location = new Point(0, 0), Visible = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left
        };
        _bar = bar;
        _cmbMode.Items.AddRange(new object[] { "CW", "RTTY", "CW+RTTY" });
        foreach (int bw in BwChoices) _cmbBw.Items.Add(bw >= 1000 ? $"{bw / 1000.0:0.#} kHz" : $"{bw} Hz");
        _cmbSrc.Items.AddRange(new object[] { "TCI", "Flex", "SDRc" });
        foreach (Control c in new Control[] { _cmbSrc, _cmbMode, _cmbBw, _numThr })
        {
            c.BackColor = Color.FromArgb(34, 38, 48); c.ForeColor = Color.Gainsboro;
        }
        foreach (var b in new[] { _btnClear, _btnSettings, _btnConnect, _btnNew, _btnHelp, _btnUpdate })
        {
            b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(40, 46, 60); b.ForeColor = Color.Gainsboro;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 100);
        }
        foreach (var b in new[] { _btnClear, _btnConnect, _btnUpdate }) b.TextChanged += (_, _) => FitButtons();
        FitButtons();
        _btnUpdate.BackColor = Color.FromArgb(30, 110, 50); _btnUpdate.ForeColor = Color.White;
        _btnUpdate.FlatAppearance.BorderColor = Color.FromArgb(80, 200, 110);
        var tip = new ToolTip();
        tip.SetToolTip(_cmbMode, L.T("Modo di decodifica"));
        tip.SetToolTip(_cmbSrc, L.T("Sorgente IQ: TCI (SunSDR2/ExpertSDR3), SmartSDR (FlexRadio DAX IQ) o SDRconnect (SDRplay)"));
        tip.SetToolTip(_cmbBw, L.T("Larghezza finestra di decodifica in split (da VFO A + offset)"));
        tip.SetToolTip(_numThr, L.T("Soglia di rilevamento (dB sopra il rumore)"));
        tip.SetToolTip(_lblSplit, L.T("Stato split letto dalla radio"));
        tip.SetToolTip(_btnSettings, L.T("Impostazioni"));
        tip.SetToolTip(_btnNew, L.T("Apri una nuova sessione (impostazioni separate)"));
        tip.SetToolTip(_btnUpdate, L.T("È disponibile una nuova release su GitHub: clic per scaricarla e installarla"));
        _btnUpdate.Click += (_, _) => StartUpdate();
        _btnHelp.Click += (_, _) => OpenHelp();
        tip.SetToolTip(_btnHelp, L.T("Guida (F1)"));
        tip.SetToolTip(_btnClear, L.T("Cancella le stazioni decodificate"));

        // the menu: two fixed columns beside the waterfall, or the auto-hiding bar (Settings → Display → Menu style)
        _colL = Column(DockStyle.Left);
        _colR = Column(DockStyle.Right);
        Controls.Add(_map);
        Controls.Add(_colL);
        Controls.Add(_colR);
        Controls.Add(bar);
        Resize += (_, _) => bar.MaximumSize = new Size(ClientSize.Width, 0);
        ApplyMenuStyle(!string.Equals(_s.MenuStyle, "BAR", StringComparison.OrdinalIgnoreCase));
    }

    private bool _side;
    private readonly Label _lblDb = new() { Text = "dB", AutoSize = true, ForeColor = Color.Gainsboro, Margin = new Padding(3, 6, 0, 3) };
    private readonly Dictionary<Control, int> _barWidths = new();

    /// <summary>Puts the controls in the side columns (side = true) or in the auto-hiding bar, at once.</summary>
    private void ApplyMenuStyle(bool side)
    {
        _side = side;
        SuspendLayout();
        if (_barWidths.Count == 0) foreach (Control c in new Control[] { _cmbSrc, _cmbMode, _cmbBw, _numThr }) _barWidths[c] = c.Width;
        foreach (var p in new[] { _bar, _colL, _colR })
        {
            foreach (Control c in p.Controls.Cast<Control>().ToList())
            {
                if (c is FlowLayoutPanel pair) pair.Controls.Clear();   // the pairs are made again
                p.Controls.Remove(c);
            }
        }
        if (side)
        {
            _lblDb.Margin = new Padding(0, 4, 4, 0);
            _colL.Controls.AddRange(new Control[] { _lblConn, _cmbSrc, _btnConnect, _cmbMode, _cmbBw, Pair(_lblDb, _numThr), _lblSplit });
            _colR.Controls.AddRange(new Control[] { _btnClear, _chkTop, Pair(_btnSettings, _btnNew, _btnHelp), _lblTest, _lblCty, _lblCluster, _lblRbn, _btnUpdate });
            _bar.Visible = false;
            _colL.Visible = _colR.Visible = true;
        }
        else
        {
            _lblDb.Margin = new Padding(3, 6, 0, 3);
            foreach (var kv in _barWidths) kv.Key.Width = kv.Value;
            _bar.Controls.AddRange(new Control[] { _lblConn, _cmbSrc, _btnConnect, _cmbMode, _lblSplit, _lblCty, _lblCluster, _cmbBw, _lblDb, _numThr,
                                                   _btnClear, _chkTop, _btnSettings, _btnNew, _btnHelp, _btnUpdate });
            _colL.Visible = _colR.Visible = false;
            _bar.Visible = false;
            _bar.BringToFront();
        }
        _map.ShowMenuHandle = !side;
        _map.BringToFront();
        if (!side) _bar.BringToFront();
        ResumeLayout(true);
        FitButtons();
        _map.Invalidate();
    }

    private FlowLayoutPanel _colL = null!, _colR = null!;
    private int _colInner = 100;
    private readonly Label _lblTest = new() { AutoSize = true, Text = "TEST", Visible = false, ForeColor = Color.Orange, Margin = new Padding(3, 3, 3, 3) };
    private readonly Label _lblRbn = new() { AutoSize = true, Text = "RBN", Visible = false, Margin = new Padding(3, 3, 3, 3) };

    private static FlowLayoutPanel Column(DockStyle dock) => new()
    {
        Dock = dock, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        BackColor = Color.FromArgb(20, 23, 31), Padding = new Padding(4, 4, 4, 4), Width = 112
    };

    private static FlowLayoutPanel Pair(params Control[] cs)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = new Padding(0), Padding = new Padding(0) };
        p.Controls.AddRange(cs);
        return p;
    }

    private void PlaceWindow()
    {
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
        var def = DefaultBounds(wa);
        Rectangle r = def;
        // bounds saved by the old vertical layout (taller than wide) are ignored
        if (_s.WindowLayout >= 2 && _s.WinW > 0 && _s.WinH > 0 && _s.WinX != int.MinValue && _s.WinW > _s.WinH)
        {
            var saved = new Rectangle(_s.WinX, _s.WinY, _s.WinW, _s.WinH);
            foreach (var scr in Screen.AllScreens)
                if (scr.WorkingArea.IntersectsWith(saved)) { r = saved; break; }
        }
        Bounds = r;
        _s.WindowLayout = 2;
    }

    private void ResetWindowSize()
    {
        var scr = Screen.FromControl(this).WorkingArea;
        WindowState = FormWindowState.Normal;
        Bounds = DefaultBounds(scr);
    }

    /// <summary>Full width, 1/4 height; session 1 at the top of the screen, the next sessions stacked below it.</summary>
    private static Rectangle DefaultBounds(Rectangle wa)
    {
        int h = wa.Height / 4;
        int slot = (AppSettings.Session - 1) % 4;
        return new Rectangle(wa.Left, wa.Top + h * slot, wa.Width, h);
    }

    private void ShowBar(double seconds)
    {
        if (_side) return;                       // side columns: nothing to show
        if (!_bar.Visible) { _bar.Visible = true; _bar.BringToFront(); }
        var until = DateTime.UtcNow.AddSeconds(seconds);
        if (until > _barHideAt) _barHideAt = until;
    }

    /// <summary>The toolbar appears when the mouse is near the top edge and hides again shortly after it leaves.</summary>
    private void UpdateBar()
    {
        if (_side) return;
        var p = PointToClient(Cursor.Position);
        bool inside = ClientRectangle.Contains(p);
        var zone = _bar.Visible ? Rectangle.Inflate(_bar.Bounds, 6, 10) : new Rectangle(0, 0, ClientSize.Width, 10);
        bool busy = _cmbSrc.DroppedDown || _cmbMode.DroppedDown || _cmbBw.DroppedDown || _numThr.Focused;
        if ((inside && zone.Contains(p)) || busy) ShowBar(1.2);
        else if (_bar.Visible && DateTime.UtcNow > _barHideAt) _bar.Visible = false;
    }

    /// <summary>Ghost filter in use: Strong while split is on, the user's own level otherwise (the saved setting is not changed).</summary>
    private int EffectiveGhost() => _eng.Split ? 2 : _s.GhostFilter;

    /// <summary>Toolbar buttons as tall as the drop-down lists next to them (not the taller default button height).</summary>
    private void FitButtons()
    {
        int h = Math.Max(18, _cmbMode.Height);
        if (_side)
        {
            // column width follows the font (Ctrl + wheel); everything inside is as wide as the column
            int cw = Math.Max(TextRenderer.MeasureText("Disconnetti", Font).Width, TextRenderer.MeasureText("CW+RTTY ▾▾", Font).Width) + 26;
            _colL.Width = _colR.Width = cw;
            int inner = cw - 8 - SystemInformation.VerticalScrollBarWidth / 3;
            foreach (Control c in new Control[] { _cmbSrc, _cmbMode, _cmbBw }) c.Width = inner - 6;
            _numThr.Width = inner - TextRenderer.MeasureText("dB", Font).Width - 14;
            _colInner = inner - 6;
        }
        foreach (var b in new[] { _btnClear, _btnSettings, _btnConnect, _btnNew, _btnHelp, _btnUpdate })
        {
            b.AutoSize = false;
            b.Padding = Padding.Empty;
            b.Margin = new Padding(3, _cmbMode.Margin.Top, 3, _cmbMode.Margin.Bottom);
            b.Height = h;
            b.Width = b.Text.Length <= 2 ? h + 6 : (_side ? _colInner : TextRenderer.MeasureText(b.Text, b.Font).Width + 16);
        }
    }

    private void ScaleUi(int step)
    {
        _s.FontSize = (float)Math.Clamp(Math.Round((_s.FontSize + step) * 2) / 2, 7, 24);
        Font = new Font("Segoe UI", _s.FontSize);
        _map.Font = new Font("Consolas", _s.FontSize);
        FitButtons();
        _map.Invalidate();
    }

    private static void OpenNewSession()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "JNR_SKM"); }
    }

    private void ApplySettings()
    {
        _cmbSrc.SelectedIndex = _s.Source == "Flex" ? 1 : _s.Source == "SdrConnect" ? 2 : 0;
        _cmbMode.SelectedIndex = _s.Mode switch { "Rtty" => 1, "Both" => 2, _ => 0 };
        int bwIdx = Array.IndexOf(BwChoices, _s.SplitBwHz);
        _cmbBw.SelectedIndex = bwIdx >= 0 ? bwIdx : 3;
        _numThr.Value = (decimal)Math.Clamp(_s.ThresholdDb, 3, 30);
        _chkTop.Checked = _s.AlwaysOnTop;
        TopMost = _s.AlwaysOnTop;
        Font = new Font("Segoe UI", _s.FontSize);
        _map.Font = new Font("Consolas", _s.FontSize);
        FitButtons();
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
        ApplyCluster();
    }

    private void PushEngineConfig()
    {
        _eng.Mode = _s.Mode switch { "Rtty" => DecodeMode.Rtty, "Both" => DecodeMode.Both, _ => DecodeMode.Cw };
        _eng.SplitBwHz = _s.SplitBwHz;
        _eng.SplitOffsetHz = _s.SplitOffsetHz;
        _eng.SpanHz = _s.SpanHz;
        _eng.ThresholdDb = _s.ThresholdDb;
        _eng.MaxChannels = _s.MaxChannels;
        // TEST: a label stays until its spot goes (white border at TestWarnSec, gone TestDeleteSec later)
        _eng.LingerSec = _s.IsTest ? Math.Max(_s.LingerSec, _s.TestWarnSec + _s.TestDeleteSec + 5) : _s.LingerSec;
        _eng.HideSilentSec = _s.IsTest ? _s.TestWarnSec + _s.TestDeleteSec : 0;
        // a station with a decoded call keeps its label through its pauses as long as its spot lives
        _eng.CallLingerSec = _s.EffectiveSilenceSec > 0 ? _s.EffectiveSilenceSec : 60;
        _map.SilentBorderSec = _s.IsTest ? _s.TestWarnSec : 0;
        _map.MaxRows = Math.Clamp(_s.LabelRows, 1, 12);
        _telnet.AggregatorMode = _s.RbnEnabled;
        _telnet.OperatorCall = _s.RbnCall.Trim().ToUpperInvariant();
        _telnet.OperatorGrid = _s.RbnGrid.Trim().ToUpperInvariant();
        _telnet.OperatorQth = _cty?.Lookup(_s.RbnCall)?.Name ?? "";
        _telnet.SoftwareVersion = AppVersion();
        _telnet.SkimmedRange = () => (_map.DecodeLo, _map.DecodeHi);
        _spots.IsKnown = c => _master?.Contains(c) ?? false;
        _eng.RttyReverse = _s.RttyReverse;
        _eng.CallRepeats = _s.CallRepeats;
        _eng.DuplicateCallHz = _s.DuplicateCallHz;
        _eng.CwBandwidthHz = _s.CwBandwidthHz;
        _eng.RttyBandwidthHz = _s.RttyBandwidthHz;
        _eng.MinSnrDb = _s.MinSnrDb;
        if (_s.UseDeepCw) System.Threading.Tasks.Task.Run(DeepCwOrt.Load);
        _eng.UseDeepCw = _s.UseDeepCw;
        _eng.DeepCwMaxChannels = _s.DeepCwMaxChannels;
        _eng.DeepCwMinSnrDb = _s.DeepCwMinSnrDb;
        _eng.GhostFilter = EffectiveGhost();
        _eng.UseBandLimits = _s.UseBandLimits;
        _eng.CwSegments = AppSettings.ParseSegments(_s.CwSegments);
        _eng.RttySegments = AppSettings.ParseSegments(_s.RttySegments);
        var m = _master;
        _eng.IsKnownCall = _s.UseMaster && m != null ? m.Contains : null;
        _eng.OnlyKnownCalls = _s.OnlyMasterCalls;
        var cty = _cty;
        if (_s.CountryFilter && cty != null && _s.AllowedCountries.Count > 0)
        {
            var allowed = new HashSet<string>(_s.AllowedCountries, StringComparer.Ordinal);
            _eng.CallAllowed = call => cty.Lookup(call) is { } en && allowed.Contains(en.Name);
        }
        else _eng.CallAllowed = null;
        _callAllowed = _eng.CallAllowed;
        _eng.ShowUnknownWhenFiltered = _s.ShowUnknownCountry;
        _eng.IsValidPrefix = cty == null ? null : call => cty.Lookup(call) != null;
        _map.CountryOf = cty == null ? null : call => cty.Lookup(call)?.Name;
    }

    private void WireEvents()
    {
        _cmbSrc.SelectedIndexChanged += (_, _) =>
        {
            string src = _cmbSrc.SelectedIndex switch { 1 => "Flex", 2 => "SdrConnect", _ => "Tci" };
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
        menu.Items.Add(L.T("Guida (F1)"), null, (_, _) => OpenHelp());
        menu.Items.Add(L.T("Novità"), null, (_, _) => ShowWhatsNew());
        var miStyle = new ToolStripMenuItem(L.T("Menu laterale (colonne)")) { CheckOnClick = true };
        miStyle.Click += (_, _) =>
        {
            _s.MenuStyle = miStyle.Checked ? "SIDE" : "BAR";
            try { _s.Save(); } catch { }
            ApplyMenuStyle(miStyle.Checked);
        };
        menu.Opening += (_, _) => miStyle.Checked = _side;
        menu.Items.Add(miStyle);
        menu.Items.Add(L.T("Waterfall sulla finestra di decodifica (Home)"), null, (_, _) => _viewCenter = null);
        menu.Items.Add(L.T("Impostazioni…"), null, (_, _) => OpenSettings());
        menu.Items.Add(L.T("Apri nuova sessione"), null, (_, _) => OpenNewSession());
        menu.Items.Add(L.T("Ripristina dimensioni (larghezza piena, 1/4 di altezza)"), null, (_, _) => ResetWindowSize());
        var topItem = new ToolStripMenuItem(L.T("Sempre in primo piano")) { CheckOnClick = true };
        topItem.CheckedChanged += (_, _) => { if (_chkTop.Checked != topItem.Checked) _chkTop.Checked = topItem.Checked; };
        menu.Opening += (_, _) => topItem.Checked = _chkTop.Checked;
        menu.Items.Add(topItem);
        var miSlices = new ToolStripMenuItem(L.T("Finestre di decodifica delle slice")) { CheckOnClick = true };
        miSlices.Click += (_, _) => { _s.ShowSliceWindows = miSlices.Checked; try { _s.Save(); } catch { } };
        menu.Opening += (_, _) => miSlices.Checked = _s.ShowSliceWindows;
        menu.Items.Add(miSlices);
        menu.Items.Add(L.T("Cancella stazioni e spot"), null, (_, _) => { _eng.Clear(); _spots.DeleteAll(); });
        menu.Items.Add(L.T("Scarica / aggiorna MASTER.DTA"), null, async (_, _) => await DownloadMaster(true));
        menu.Items.Add(L.T("Apri log SmartSDR"), null, (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(FlexRadio.LogPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "JNR_SKM"); }
        });
        menu.Items.Add(L.T("Apri log degli spot"), null, (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SpotManager.LogPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "JNR_SKM"); }
        });
        _map.ContextMenuStrip = menu;

        _map.MenuHandleClicked += () => ShowBar(4);
        _map.ScaleSteps += ScaleUi;
        _map.FrequencyClicked += f =>
        {
            if (_radio.IsConnected) _radio.Tune(_eng.Split ? 1 : 0, f);
        };
        _map.RowsChanged += r => { _s.LabelRows = r; try { _s.Save(); } catch { } };
        _map.ChannelClicked += v =>
        {
            // centre the waterfall on the spot; in split it stays still and only the red TX line moves
            if (!_eng.Split) _viewCenter = v.FreqHz;
            _viewVfoA = _eng.VfoAHz;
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
        _eng.ChannelDropped += (call, f, why) => SpotManager.Log($"  etichetta {call} {f / 1000:F2} tolta dallo skimmer: {why}");
        _eng.CallsignFound += ch =>
        {
            bool five = _eng.Now - ch.FiveNnAt < _s.FiveNnHoldSec;
            string tail = ch.Text.Length > 60 ? ch.Text.ToString(ch.Text.Length - 60, 60) : ch.Text.ToString();
            bool cq = tail.Contains("CQ") || tail.Contains("TEST") || tail.Contains("QRZ");
            bool calling = _eng.IsCallingCq(ch);
            bool correction = ch.PreviousCallsign is { } pc && TextAnalyzer.Related(pc, ch.Callsign!) && _spots.Has(pc);
            // the vote replaced a partial/busted copy: its spot goes away at once
            // ...unless another channel (the real station, when this one is a weak ghost of it) still decodes that call
            if (ch.PreviousCallsign is { } prev && TextAnalyzer.Related(prev, ch.Callsign!) && !SpotManager.StillHeard(_lastSnap, prev, ch.FreqHz, ch.Id))
                _spots.Remove(prev, ch.FreqHz, $"voto: corretto in {ch.Callsign}");
            // TEST mode: only stations calling CQ / TEST / QRZ are spotted (the rest is picked up once they call).
            // A correction of a station already spotted is always sent, or the station would lose its spot.
            if (_s.IsTest && !calling && !correction) return;
            _spots.Spot(ch.Callsign!, ch.FreqHz, ch.Mode, five, ch.SnrDb, ch.Wpm, cq || calling, ch.Id);
        };
        _eng.SliceFiveNn += (name, hz) => _ham.Notify(HamAlertKind.FiveNnSlice, $"5NN slice {name} {hz / 1000.0:F2} kHz", "s5nn" + name + (int)(hz / 200));
        _eng.CallsignFound += ch =>
        {
            if (ch.Callsign != null && HamAlert.IsWanted(ch.Callsign, _s.HamAlertWantedList))
                _ham.Notify(HamAlertKind.Wanted, L.F("Wanted {0} su {1} kHz", ch.Callsign, ((long)ch.FreqHz / 10 * 10 / 1000.0).ToString("F2", CultureInfo.InvariantCulture)), "w" + ch.Callsign);
        };
        _eng.FiveNnFound += ch =>
        {
            if (_s.IsTest) return;                         // no 5NN function in TEST mode
            lock (_trail) _trail.Add(ch.FreqHz, Environment.TickCount64 / 1000.0);
            _ham.Notify(HamAlertKind.FiveNnChannel, $"5NN {ch.FreqHz / 1000.0:F2} kHz {ch.Callsign ?? ""}".TrimEnd(), "5nn" + (int)(ch.FreqHz / 200));
            string label = ch.Callsign ?? "5NN";
            _spots.Spot(label, ch.FreqHz, ch.Mode, true, ch.SnrDb, ch.Wpm, false, ch.Id);
            _alerts.Enqueue($"5NN  {ch.FreqHz / 1000.0:F2}  {ch.Callsign ?? ""}".Trim());
        };

        FormClosing += (_, _) => { _ham.Dispose(); foreach (var w in _sliceWins.Values) w.ForceClose(); try { _s.Save(); } catch { } Shutdown(); };
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { _eng.Clear(); _spots.DeleteAll(); }
            if (e.KeyCode == Keys.Home) _viewCenter = null;
            if (e.KeyCode == Keys.F1) { OpenHelp(); e.Handled = true; }
        };
    }

    private void OpenSettings()
    {
        using var f = new SettingsForm(_s, () => _master, () => _cty);
        f.ReconnectCluster = (h, p, l, c) =>
        {
            _clusterKey = $"{h}|{p}|{l}|{c}";
            _cluster.Start(h, p, l.Length > 0 ? l : "NOCALL", c);
        };
        bool top = TopMost;
        TopMost = false;
        var res = f.ShowDialog(this);
        if (f.NewMaster != null) _master = f.NewMaster;
        if (f.NewCty != null) { _cty = f.NewCty; ApplySettings(); }
        if (f.FoundRelease != null) ShowUpdate(f.FoundRelease);
        if (res == DialogResult.OK)
        {
            var old = _s;
            _s = f.Result;
            _s.WinX = old.WinX; _s.WinY = old.WinY; _s.WinW = old.WinW; _s.WinH = old.WinH;
            bool sourceChanged = old.Source != _s.Source;
            bool reconnect = sourceChanged || old.Host != _s.Host || old.Port != _s.Port || old.Receiver != _s.Receiver ||
                             old.IqSampleRate != _s.IqSampleRate || old.SwapIq != _s.SwapIq || old.FlexHost != _s.FlexHost ||
                             old.FlexPort != _s.FlexPort || old.FlexUdpPort != _s.FlexUdpPort || old.FlexDaxIqChannel != _s.FlexDaxIqChannel ||
                             old.SdrcHost != _s.SdrcHost || old.SdrcPort != _s.SdrcPort || old.SdrcIqKHz != _s.SdrcIqKHz;
            ApplySettings();
            bool side = !string.Equals(_s.MenuStyle, "BAR", StringComparison.OrdinalIgnoreCase);
            if (side != _side) ApplyMenuStyle(side);
            _s.Save();
            if (reconnect) SwitchRadio();
        }
        PushEngineConfig();
        TopMost = _s.AlwaysOnTop && top;
    }

    // ------------------------------------------------------------------ radio source

    private IRadioSource CreateRadio()
    {
        IRadioSource r = _s.Source switch
        {
            "Flex" => new FlexRadio(() => _s),
            "SdrConnect" => new SdrConnectRadio(() => _s),
            _ => new TciRadio(() => _s),
        };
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
        if (!up) { _spots.Forget(); _ham.Notify(HamAlertKind.Link, L.T("Radio scollegata"), "radio-down"); }
    }

    private void OnRadioIq(float[] iq, int n, int fs)
    {
        var r = _radio;
        _eng.DdsHz = r.DdsHz; _eng.VfoAHz = r.VfoAHz; _eng.VfoBHz = r.VfoBHz; _eng.Split = r.Split && !_s.IsTest; _eng.GhostFilter = EffectiveGhost();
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

    private void UpdateSliceWindows(IRadioSource radio)
    {
        bool show = _s.ShowSliceWindows && radio.IsConnected && radio.IqRunning;
        var list = new List<(string Name, double Hz)>();
        if (show) foreach (var sl in radio.Slices) if (sl.Hz > 0 && list.All(x => x.Name != sl.Name)) list.Add((sl.Name, sl.Hz));
        _eng.SetSlices(list);
        var views = _eng.SliceViews();
        foreach (var kv in _sliceWins)
            if (kv.Value.Visible && (!show || views.All(v => v.Name != kv.Key))) kv.Value.Hide();
        foreach (var v in views)
        {
            if (!_sliceWins.TryGetValue(v.Name, out var win))
            {
                var cfg = _s.SliceWindows.FirstOrDefault(c => c.Name == v.Name);
                bool fresh = cfg == null;
                if (cfg == null)
                {
                    cfg = new SliceWinCfg { Name = v.Name, BlinkOn5nn = v.Name != "A" };
                    _s.SliceWindows.Add(cfg);
                }
                win = new SliceWindow(cfg) { CallCheck = w => _eng.IsValidPrefix?.Invoke(w) ?? true };
                bool onScreen = false;
                foreach (var scr in Screen.AllScreens)
                    if (cfg.X != int.MinValue && scr.WorkingArea.IntersectsWith(new Rectangle(cfg.X, cfg.Y, 80, 40))) onScreen = true;
                if (fresh || !onScreen)
                {
                    int idx = Math.Max(0, v.Name[0] - 'A');
                    win.Location = new Point(Left + 30 + 40 * idx, Top + Height + 10 + 30 * idx);
                    if (!Screen.FromControl(this).WorkingArea.Contains(win.Location)) win.Location = new Point(Left + 30 + 40 * idx, Top + 60 + 30 * idx);
                }
                else win.Location = new Point(cfg.X, cfg.Y);
                win.Changed += () => _sliceDirty = true;
                win.HideAllRequested += () => { _s.ShowSliceWindows = false; _sliceDirty = true; };
                _sliceWins[v.Name] = win;
            }
            win.SetView(v);
            if (!win.Visible) win.Show();   // no owner: stays visible when this window is minimised
        }
        if (_sliceDirty && (DateTime.Now - _sliceSaved).TotalSeconds > 2) { _sliceDirty = false; _sliceSaved = DateTime.Now; try { _s.Save(); } catch { } }
    }

    private void UiTick()
    {
        var radio = _radio;
        bool up = radio.IsConnected;
        bool iqOn = radio.IqRunning;
        _eng.DdsHz = radio.DdsHz; _eng.VfoAHz = radio.VfoAHz; _eng.VfoBHz = radio.VfoBHz; _eng.Split = radio.Split && !_s.IsTest; _eng.GhostFilter = EffectiveGhost();
        UpdateSliceWindows(radio);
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
        if (hi <= lo) hi = lo + 1;
        double vlo = lo, vhi = hi;
        if (split && _eng.DdsHz > 0 && _eng.VfoAHz > 0)
        {
            // split: the waterfall shows the DX (VFO A) and the decode window together and stays still;
            // only the red TX line follows VFO B
            _viewCenter = null;
            double a = _eng.VfoAHz;
            vlo = Math.Min(lo, a) - Math.Max(150, (hi - lo) * 0.08);
            vhi = Math.Max(hi, a) + Math.Max(100, (hi - lo) * 0.05);
            vlo = Math.Round(vlo / 10) * 10; vhi = Math.Round(vhi / 10) * 10;
        }
        // the operator tuned VFO A somewhere else (not to the spot): follow the decode window again
        if (_viewCenter is double vc0 && Math.Abs(_eng.VfoAHz - _viewVfoA) > 50 && Math.Abs(_eng.VfoAHz - vc0) > 50) _viewCenter = null;
        if (_viewCenter is double vc && _eng.DdsHz > 0)
        {
            double half = (hi - lo) / 2;
            vlo = Math.Round(vc - half); vhi = vlo + (hi - lo);
            if (Math.Abs(vlo - lo) < 1) _viewCenter = null;     // already centred: follow the window again
        }
        _map.Lo = vlo; _map.Hi = vhi;
        _map.DecodeLo = lo; _map.DecodeHi = hi;
        _map.VfoA = _eng.VfoAHz; _map.VfoB = _eng.VfoBHz; _map.Split = split;
        var (dxCall, dxCluster) = split ? DxStation(_eng.VfoAHz) : (null, false);
        _map.DxCall = dxCall; _map.DxFromCluster = dxCluster;

        _spots.UpdateMarkers(split && _eng.DdsHz > 0, lo, hi);
        List<(double F, int Rank)> marks; int trend;
        lock (_trail)
        {
            _trail.LifeSec = Math.Clamp(_s.FiveNnLifeMin, 1, 60) * 60.0;
            if (!split) _trail.Clear();
            _trail.Prune(Environment.TickCount64 / 1000.0);
            marks = _trail.Items();
            trend = split ? _trail.Trend(_eng.VfoBHz) : 0;
        }
        _spots.Expire5nn();
        _spots.UpdateFiveNnMarks(marks);
        _spots.UpdateTrend(trend, _eng.VfoBHz);
        _map.FiveNnMarks = _s.ShowFiveNnMarks ? marks : Array.Empty<(double, int)>();
        _map.FiveNnSymbol = _s.FiveNnSymbol;
        _map.TrendDir = _s.TrendBar ? trend : 0;
        _map.TrendColor = Color.FromArgb(255, Color.FromArgb(_s.TrendColor));
        _map.FiveNnFontSize = _s.FiveNnFontSize; _map.TrendFontSize = _s.TrendFontSize;
        _map.TrendLeft = SpotManager.Sym(_s.TrendSymbolLeft, "\u25C4"); _map.TrendRight = SpotManager.Sym(_s.TrendSymbolRight, "\u25BA");
        while (_specQueue.TryDequeue(out var fr)) _map.AddSpectrum(fr);
        var snap = _eng.Snapshot();
        _lastSnap = snap;
        _map.Channels = snap;
        string hint = radio.Kind == "Flex"
            ? L.F("Avviare SmartSDR e assegnare DAX IQ {0} al panadapter.", _s.FlexDaxIqChannel)
            : radio.Kind == "SDRc"
            ? L.T("Avviare SDRconnect, premere Start e abilitare il WebSocket server (porta 5454).")
            : L.T("Avviare ExpertSDR3 e abilitare TCI.");
        _map.Message = !up
            ? $"{L.T("Non connesso a")} {radio.Kind} {(radio.Endpoint.Length > 0 ? radio.Endpoint : "")}\n{radio.LastError}\n{hint}"
            : !iqOn ? $"{L.T("Connesso, in attesa del flusso IQ…")}\n{radio.LastError}\n{radio.Diagnostics}\n{hint}" +
                      (radio.Kind == "Flex" ? $"\nLog: {FlexRadio.LogPath}" : "")
            : L.T("In ascolto…");

        string F(double f) => f > 0 ? (f / 1000.0).ToString("F2", CultureInfo.InvariantCulture) : "---";
        string mode = split ? $"split +{_s.SplitOffsetHz} Hz" : (_s.SpanHz > 0 ? $"±{_s.SpanHz / 2000.0:0.#} kHz" : L.T("banda IQ"));

        while (_alerts.TryDequeue(out var msg))
        {
            _alertText = msg;
            _alertIs5nn = msg.StartsWith("5NN");
            _alertUntil = DateTime.UtcNow.AddSeconds(_alertIs5nn ? Math.Clamp(_s.Spot5nnSec, 5, 600) : 6);   // 5NN: until 30 s or a newer one
            if (_s.Beep5nn && msg.StartsWith("5NN")) System.Media.SystemSounds.Exclamation.Play();
        }
        bool alertOn = DateTime.UtcNow < _alertUntil;
        _map.Alert = alertOn ? _alertText : "";
        _map.AlertIs5nn = alertOn && _alertIs5nn;

        // one compact status line drawn over the waterfall's top-left corner
        int visible = 0;
        foreach (var c in snap) if (c.Visible) visible++;
        string tel = _telnet.Running ? $"Telnet :{_telnet.Port} ({_telnet.ClientCount})" : "Telnet off";
        // cluster link indicator: green = logged in, yellow = connecting, red = error (retrying)
        var (cluText, cluCol, cluTip) = ClusterIndicator();
        _lblCluster.Text = "● " + cluText; _lblCluster.ForeColor = cluCol;
        if (_tipBar.GetToolTip(_lblCluster) != cluTip) _tipBar.SetToolTip(_lblCluster, cluTip);
        bool ctyOn = _callAllowed != null;
        _lblCty.Visible = ctyOn;
        if (ctyOn)
        {
            string ctip = L.F("Filtro country attivo: {0} country", _s.AllowedCountries.Count) +
                          (_s.CountryPresetName.Length > 0 ? L.F("\nPreset: {0}", _s.CountryPresetName) : "");
            if (_tipBar.GetToolTip(_lblCty) != ctip) _tipBar.SetToolTip(_lblCty, ctip);
        }
        bool cluOn = _s.ClusterEnabled && !_s.RbnEnabled;
        _lblCluster.Visible = cluOn;
        bool rbnReady = _s.TelnetEnabled && _s.RbnCall.Length > 0 && _s.RbnGrid.Trim().Length >= 4;
        string rbn = !_s.RbnEnabled ? "" : rbnReady ? $"RBN {SpotManager.RbnSpotter(_s.RbnCall)} · {_telnet.ClientCount}" : L.T("RBN: manca nominativo, locatore o telnet");
        // indicators live in the right-hand column (nothing drawn over the waterfall)
        _lblTest.Visible = _s.IsTest;
        _lblRbn.Visible = _s.RbnEnabled;
        _lblRbn.Text = rbn.Replace(" · ", "\n");
        _lblRbn.ForeColor = _s.RbnEnabled && rbnReady ? Color.LimeGreen : Color.IndianRed;
        if (!_side)
            _map.Badges = new[]
            {
                (_s.IsTest ? "TEST" : "", Color.Orange),
                (cluOn ? "● " + cluText : "", cluCol),
                (ctyOn ? "CTY FLT ON" : "", Color.FromArgb(90, 190, 255)),
                (rbn, _s.RbnEnabled && rbnReady ? Color.LimeGreen : Color.IndianRed),
            };
        else _map.Badges = Array.Empty<(string, Color)>();
        string clu = "", flt = "";
        string mst = _master != null ? $"MASTER {_master.Count / 1000}k" : "no MASTER";
        string warn = Interlocked.Read(ref _dspDrops) > 0 ? L.T(" · ⚠ PC lento: usare 48 kHz o meno canali") : "";
        if (_s.UseDeepCw && DeepCw.LoadError != null) warn += L.F(" · ⚠ DeepCW non disponibile ({0}): decodificatore classico", DeepCw.LoadError);
        if (_s.UseDeepCw && DeepCw.Available && DeepCw.AvgJobMs > 700) _ham.Notify(HamAlertKind.Slow, L.F("DeepCW lento: {0:0} ms per finestra", DeepCw.AvgJobMs), "slow");
        if (_s.UseDeepCw && DeepCw.Available && DeepCw.AvgJobMs > 0)
            warn += $" · DeepCW {DeepCw.AvgJobMs:0} ms" + (DeepCw.AvgJobMs > 700 ? L.T(" ⚠ lento: ridurre i canali DeepCW") : "");
        if (_eng.ChannelsFull) warn += L.F(" · ⚠ decoder tutti occupati ({0}): aumentare Canali massimi", _eng.MaxChannels);
        string lost = radio is FlexRadio fx ? $" · {fx.LostPackets} {L.T("persi")}" : "";
        string conn = up ? (iqOn ? radio.Kind + " IQ" : radio.Kind) : radio.Kind + " off";
        _map.Status = $"{conn} · A {F(_eng.VfoAHz)}  B {F(_eng.VfoBHz)} · {(split ? "SPLIT · Ghost " + L.T("Forte") + " " : "")}{mode} · {visible} {L.T("stazioni")} · {radio.IqLevel}{lost} · {tel}{clu}{flt} · {mst}{warn}" + (_viewCenter != null ? L.T(" · vista centrata sullo spot (Home = ripristina)") : "");

        UpdateBar();

        if ((DateTime.UtcNow - _lastExpire).TotalSeconds >= 2)
        {
            _lastExpire = DateTime.UtcNow;
            // stations still transmitting keep their spot alive
            foreach (var c in snap)
            {
                // a reading faster than 44 WPM is noise: its spot goes
                // (a weak ghost of a strong station, 20 Hz away, can read wild speeds: it does not delete the station's spot)
                if (c.TooFast && c.Callsign != null)
                {
                    if (_spots.Has(c.Callsign) && !SpotManager.StillHeard(snap, c.Callsign, c.FreqHz, c.Id)) _spots.Remove(c.Callsign, c.FreqHz, $"velocità sopra {_eng.MaxSpotWpm:0} WPM per {SkimmerEngine.FastHoldSec:0} s");
                    continue;
                }
                if (c.LastCharAgo > 5) continue;
                // pile-up: several stations on one frequency take turns on one channel. A spot whose call is still
                // in the channel's recent text is still on the air, even if the channel now shows another call.
                _spots.TouchHeard(c.FreqHz, c.Text);
                // the channel that produced a spot is still on the air: the spot stays, even if the channel now shows
                // the call of a station it is working (a run station often does not send its own call every over)
                _spots.TouchChannel(c.Id, c.FreqHz);
                if (c.Callsign != null)
                {
                    if (_spots.Has(c.Callsign)) _spots.Touch(c.Callsign, c.FreqHz);
                    else if (c.Visible && (!_s.IsTest || c.Cq))   // back on the air (TEST: once it calls CQ/TEST/QRZ)
                        _spots.Spot(c.Callsign, c.FreqHz, c.Mode, !_s.IsTest && c.FiveNnAgo < _s.FiveNnHoldSec, c.SnrDb, c.Wpm, c.Cq, c.Id);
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
        _cluster.Stop();
        _checkTimer.Stop();
        _telnet.Stop();
        _running = false;
        _iqQueue.CompleteAdding();
    }
}
