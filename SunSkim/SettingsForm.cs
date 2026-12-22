using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SunSkim;

public sealed class SettingsForm : Form
{
    public AppSettings Result { get; }
    /// <summary>Set when MASTER.DTA was downloaded or loaded in this dialog.</summary>
    public MasterDb? NewMaster { get; private set; }

    private readonly Func<MasterDb?> _currentMaster;

    // connection
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly TextBox _fHost = new() { Width = 140 };
    private readonly NumericUpDown _fPort = Num(1, 65535);
    private readonly NumericUpDown _fUdp = Num(0, 65535);
    private readonly NumericUpDown _fDax = Num(1, 4);
    private readonly TextBox _host = new() { Width = 140 };
    private readonly NumericUpDown _port = Num(1, 65535);
    private readonly NumericUpDown _rx = Num(0, 1);
    private readonly ComboBox _sr = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox _swap = Chk(L.T("Inverti I/Q (se le frequenze risultano speculari)"));
    private readonly CheckBox _auto = Chk(L.T("Connetti all'avvio"));
    // decoding
    private readonly NumericUpDown _cwBw = Num(30, 1000);
    private readonly NumericUpDown _ryBw = Num(40, 300);
    private readonly NumericUpDown _minSnr = Num(4, 30);
    private readonly ComboBox _ghost = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly NumericUpDown _offset = Num(0, 5000);
    private readonly NumericUpDown _span = Num(0, 192000);
    private readonly NumericUpDown _maxCh = Num(1, 120);
    private readonly NumericUpDown _linger = Num(3, 600);
    private readonly NumericUpDown _repeats = Num(1, 3);
    private readonly NumericUpDown _dupHz = Num(0, 2000);
    private readonly CheckBox _rttyRev = Chk(L.T("RTTY invertito (mark = tono basso)"));
    private readonly CheckBox _limits = Chk(L.T("Applica limiti di banda (CW e RTTY solo nei rispettivi segmenti)"));
    private readonly TextBox _cwSeg = new() { Multiline = true, Width = 420, Height = 48, ScrollBars = ScrollBars.Vertical };
    private readonly TextBox _rySeg = new() { Multiline = true, Width = 420, Height = 48, ScrollBars = ScrollBars.Vertical };
    // spots / telnet / markers
    private readonly CheckBox _spots = Chk(L.T("Invia spot al SunSDR2 (TCI)"));
    private readonly CheckBox _spot5 = Chk(L.T("Spot evidenziato quando si decodifica 5NN"));
    private readonly NumericUpDown _life = Num(1, 120);
    private readonly CheckBox _flexSpots = Chk(L.T("Invia spot al panadapter SmartSDR (FlexRadio)"));
    private readonly NumericUpDown _silence = Num(0, 3600);
    private readonly CheckBox _markers = Chk(L.T("Mostra inizio/fine finestra split sul panadapter (solo con split attivo)"));
    private readonly TextBox _mStart = new() { Width = 50 };
    private readonly TextBox _mEnd = new() { Width = 50 };
    private readonly Button _cMark = new() { Text = L.T("Colore"), Width = 70 };
    private readonly CheckBox _telnet = Chk(L.T("Server Telnet per log esterni (Log4OM, N1MM, …)"));
    private readonly NumericUpDown _tPort = Num(1, 65535);
    private readonly TextBox _tSpotter = new() { Width = 120 };
    private readonly CheckBox _tRemote = Chk(L.T("Accetta connessioni da altri PC della rete"));
    // master
    private readonly CheckBox _useMaster = Chk(L.T("Usa MASTER.DTA: nominativo noto = confermato subito"));
    private readonly CheckBox _onlyMaster = Chk(L.T("Spot solo per nominativi presenti in MASTER.DTA"));
    private readonly TextBox _mUrl = new() { Width = 330 };
    private readonly TextBox _mPath = new() { Width = 330 };
    private readonly NumericUpDown _mAuto = Num(0, 60);
    private readonly Label _mStatus = new() { AutoSize = true, MaximumSize = new Size(440, 0) };
    private readonly Button _mDownload = new() { Text = L.T("Scarica ora"), AutoSize = true };
    private readonly Button _mBrowse = new() { Text = L.T("Carica file…"), AutoSize = true };
    // display
    private readonly NumericUpDown _hold5 = Num(3, 300);
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _beep = Chk(L.T("Avviso sonoro su 5NN"));
    private readonly NumericUpDown _font = new() { Minimum = 7, Maximum = 24, DecimalPlaces = 1, Increment = 0.5m, Width = 90 };
    private readonly Button _cCw = new() { Text = "CW", Width = 70 };
    private readonly Button _cRy = new() { Text = "RTTY", Width = 70 };
    private readonly Button _c5 = new() { Text = "5NN", Width = 70 };

    private static NumericUpDown Num(decimal min, decimal max) => new() { Minimum = min, Maximum = max, Width = 90 };
    private static CheckBox Chk(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(3, 4, 3, 2) };

    public SettingsForm(AppSettings current, Func<MasterDb?> currentMaster)
    {
        Result = current.Clone();
        _currentMaster = currentMaster;
        Text = L.T("JNR_SKM - Impostazioni") + (AppSettings.Session > 1 ? L.F(" (sessione {0})", AppSettings.Session) : "");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(520, 560);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(Page(L.T("Decodifica"), t =>
        {
            Header(t, L.T("Filtri e soglie"));
            Row(t, L.T("Larghezza filtro CW (Hz)"), _cwBw);
            Row(t, L.T("Larghezza filtro RTTY per tono (Hz)"), _ryBw);
            Row(t, L.T("SNR minimo per carattere (dB)"), _minSnr);
            _ghost.Items.AddRange(new object[] { "Off", L.T("Normale (scarta parole tipo EEIE, T, E…)"), L.T("Forte (mostra solo con nominativo)") });
            Row(t, L.T("Filtro caratteri fantasma"), _ghost);
            Row(t, L.T("Ripetizioni per confermare nominativo"), _repeats);
            Row(t, L.T("Nominativo doppio entro (Hz): tieni il più forte, 0 = off"), _dupHz);
            Full(t, _rttyRev);
            Header(t, L.T("Finestra di decodifica"));
            Row(t, L.T("Inizio finestra split sopra VFO A (Hz)"), _offset);
            Row(t, L.T("Ampiezza senza split (Hz, 0 = banda IQ)"), _span);
            Row(t, L.T("Canali massimi"), _maxCh);
            Row(t, L.T("Rimuovi stazione dopo (s) senza segnale"), _linger);
            Header(t, L.T("Limiti di banda (kHz, separati da virgola)"));
            Full(t, _limits);
            Full(t, new Label { Text = L.T("Segmenti CW:"), AutoSize = true });
            Full(t, _cwSeg);
            Full(t, new Label { Text = L.T("Segmenti RTTY:"), AutoSize = true });
            Full(t, _rySeg);
            var reset = new Button { Text = L.T("Segmenti predefiniti IARU R1"), AutoSize = true };
            reset.Click += (_, _) => { var d = new AppSettings(); _cwSeg.Text = d.CwSegments; _rySeg.Text = d.RttySegments; };
            Full(t, reset);
        }));
        tabs.TabPages.Add(Page("Spot / Telnet", t =>
        {
            Header(t, L.T("Spot sulla radio"));
            _spots.Text = L.T("Invia spot alla radio (SunSDR2 via TCI / FlexRadio)");
            Full(t, _spots);
            Full(t, _flexSpots);
            Full(t, _spot5);
            Row(t, L.T("Durata massima spot (minuti)"), _life);
            Row(t, L.T("Cancella spot se il nominativo tace da (s, 0 = mai)"), _silence);
            Header(t, L.T("Finestra split sul panadapter"));
            Full(t, _markers);
            var mk = new FlowLayoutPanel { AutoSize = true };
            mk.Controls.AddRange(new Control[] { new Label { Text = L.T("inizio"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _mStart,
                new Label { Text = L.T("fine"), AutoSize = true, Margin = new Padding(8, 6, 3, 3) }, _mEnd, _cMark });
            Row(t, L.T("Caratteri"), mk);
            Header(t, L.T("Server Telnet (formato DX cluster)"));
            Full(t, _telnet);
            Row(t, L.T("Porta"), _tPort);
            Row(t, L.T("Nominativo spotter"), _tSpotter);
            Full(t, _tRemote);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(470, 0), ForeColor = Color.DimGray,
                Text = L.T("Log4OM: Cluster → aggiungi un nodo con indirizzo 127.0.0.1 e la porta indicata. ") +
                       L.T("Il server chiede 'login:' e accetta qualsiasi nominativo.")
            });
        }));
        tabs.TabPages.Add(Page("MASTER.DTA", t =>
        {
            Header(t, L.T("Database Super Check Partial"));
            Full(t, _useMaster);
            Full(t, _onlyMaster);
            Row(t, L.T("URL download"), _mUrl);
            Row(t, L.T("File (vuoto = predefinito)"), _mPath);
            Row(t, L.T("Aggiorna automaticamente ogni (giorni, 0 = mai)"), _mAuto);
            var b = new FlowLayoutPanel { AutoSize = true };
            b.Controls.AddRange(new Control[] { _mDownload, _mBrowse });
            Full(t, b);
            Full(t, _mStatus);
        }));
        tabs.TabPages.Add(Page(L.T("Connessione"), t =>
        {
            Header(t, L.T("Sorgente del flusso IQ"));
            _source.Items.AddRange(new object[] { "TCI — SunSDR2 / ExpertSDR3", "SmartSDR — FlexRadio (DAX IQ)" });
            Row(t, "Radio", _source);
            Header(t, "TCI (ExpertSDR3)");
            Row(t, "Host", _host);
            Row(t, L.T("Porta"), _port);
            Row(t, L.T("Ricevitore (TRX)"), _rx);
            _sr.Items.AddRange(new object[] { "48000", "96000", "192000" });
            Header(t, "SmartSDR (FlexRadio)");
            Row(t, L.T("Indirizzo IP (vuoto = ricerca automatica)"), _fHost);
            Row(t, L.T("Porta API TCP"), _fPort);
            Row(t, L.T("Porta UDP locale (0 = automatica)"), _fUdp);
            Row(t, L.T("Canale DAX IQ"), _fDax);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(470, 0), ForeColor = Color.DimGray,
                Text = L.T("In SmartSDR assegnare il canale DAX IQ scelto al panadapter da decodificare (menu DAX del panadapter). ") +
                       L.T("Lo split è attivo quando la trasmissione è sulla slice B dello stesso panadapter (VFO A = slice A, VFO B = slice TX).")
            });
            Header(t, L.T("Comune"));
            Row(t, L.T("Campionamento IQ"), _sr);
            Full(t, _swap);
            Full(t, _auto);
        }));
        tabs.TabPages.Add(Page(L.T("Visualizzazione"), t =>
        {
            _lang.Items.AddRange(new object[] { L.T("Automatica (Windows / installazione)"), "Italiano", "English" });
            Row(t, L.T("Lingua") + " / Language", _lang);
            Row(t, L.T("Evidenziazione 5NN (s)"), _hold5);
            Full(t, _beep);
            Row(t, L.T("Dimensione carattere"), _font);
            var colors = new FlowLayoutPanel { AutoSize = true };
            colors.Controls.AddRange(new Control[] { _cCw, _cRy, _c5 });
            Row(t, L.T("Colori"), colors);
        }));

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = L.T("Annulla"), DialogResult = DialogResult.Cancel, Width = 90 };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Height = 38, Dock = DockStyle.Bottom, Padding = new Padding(6) };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        AcceptButton = ok; CancelButton = cancel;
        Controls.Add(tabs);
        Controls.Add(buttons);

        LoadValues();
        ok.Click += (_, _) => StoreValues();
        _mDownload.Click += async (_, _) => await Download();
        _mBrowse.Click += (_, _) => Browse();
    }

    private static TabPage Page(string title, Action<TableLayoutPanel> fill)
    {
        var p = new TabPage(title) { AutoScroll = true };
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(8), Location = new Point(0, 0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fill(t);
        p.Controls.Add(t);
        return p;
    }
    private static void Row(TableLayoutPanel t, string label, Control c)
    {
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 3) });
        t.Controls.Add(c);
    }
    private static void Full(TableLayoutPanel t, Control c) { t.Controls.Add(c); t.SetColumnSpan(c, 2); }
    private static void Header(TableLayoutPanel t, string s) =>
        Full(t, new Label { Text = s, AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(3, 10, 3, 3) });

    private static decimal Clamp(double v, NumericUpDown n) => Math.Clamp((decimal)v, n.Minimum, n.Maximum);

    private void LoadValues()
    {
        var s = Result;
        _source.SelectedIndex = s.Source == "Flex" ? 1 : 0;
        _fHost.Text = s.FlexHost; _fPort.Value = Clamp(s.FlexPort, _fPort); _fUdp.Value = Clamp(s.FlexUdpPort, _fUdp);
        _fDax.Value = Clamp(s.FlexDaxIqChannel, _fDax);
        _host.Text = s.Host; _port.Value = Clamp(s.Port, _port); _rx.Value = Clamp(s.Receiver, _rx);
        _sr.SelectedItem = s.IqSampleRate.ToString(); if (_sr.SelectedIndex < 0) _sr.SelectedIndex = 0;
        _swap.Checked = s.SwapIq; _auto.Checked = s.AutoConnect;
        _cwBw.Value = Clamp(s.CwBandwidthHz, _cwBw); _ryBw.Value = Clamp(s.RttyBandwidthHz, _ryBw);
        _minSnr.Value = Clamp(s.MinSnrDb, _minSnr); _ghost.SelectedIndex = Math.Clamp(s.GhostFilter, 0, 2);
        _offset.Value = Clamp(s.SplitOffsetHz, _offset); _span.Value = Clamp(s.SpanHz, _span);
        _maxCh.Value = Clamp(s.MaxChannels, _maxCh); _linger.Value = Clamp(s.LingerSec, _linger);
        _repeats.Value = Clamp(s.CallRepeats, _repeats); _dupHz.Value = Clamp(s.DuplicateCallHz, _dupHz); _rttyRev.Checked = s.RttyReverse;
        _limits.Checked = s.UseBandLimits; _cwSeg.Text = s.CwSegments; _rySeg.Text = s.RttySegments;
        _spots.Checked = s.SendSpots; _spot5.Checked = s.Spot5nn; _life.Value = Clamp(s.SpotLifetimeMin, _life);
        _flexSpots.Checked = s.FlexSendSpots; _silence.Value = Clamp(s.SpotSilenceSec, _silence);
        _markers.Checked = s.ShowSplitMarkers; _mStart.Text = s.MarkerStart; _mEnd.Text = s.MarkerEnd;
        _telnet.Checked = s.TelnetEnabled; _tPort.Value = Clamp(s.TelnetPort, _tPort); _tSpotter.Text = s.TelnetSpotter;
        _tRemote.Checked = s.TelnetAllowRemote;
        _useMaster.Checked = s.UseMaster; _onlyMaster.Checked = s.OnlyMasterCalls; _mUrl.Text = s.MasterUrl;
        _mPath.Text = s.MasterPath; _mAuto.Value = Clamp(s.MasterAutoUpdateDays, _mAuto);
        _lang.SelectedIndex = s.Language == "it" ? 1 : s.Language == "en" ? 2 : 0;
        _hold5.Value = Clamp(s.FiveNnHoldSec, _hold5); _beep.Checked = s.Beep5nn; _font.Value = Clamp(s.FontSize, _font);
        SetColorButton(_cCw, s.ColorCw); SetColorButton(_cRy, s.ColorRtty); SetColorButton(_c5, s.Color5nn); SetColorButton(_cMark, s.ColorMarker);
        _cCw.Click += (_, _) => s.ColorCw = PickColor(_cCw, s.ColorCw);
        _cRy.Click += (_, _) => s.ColorRtty = PickColor(_cRy, s.ColorRtty);
        _c5.Click += (_, _) => s.Color5nn = PickColor(_c5, s.Color5nn);
        _cMark.Click += (_, _) => s.ColorMarker = PickColor(_cMark, s.ColorMarker);
        ShowMasterStatus(_currentMaster());
    }

    private void StoreValues()
    {
        var s = Result;
        s.Source = _source.SelectedIndex == 1 ? "Flex" : "Tci";
        s.FlexHost = _fHost.Text.Trim(); s.FlexPort = (int)_fPort.Value; s.FlexUdpPort = (int)_fUdp.Value;
        s.FlexDaxIqChannel = (int)_fDax.Value;
        s.Host = _host.Text.Trim().Length > 0 ? _host.Text.Trim() : "127.0.0.1";
        s.Port = (int)_port.Value; s.Receiver = (int)_rx.Value;
        s.IqSampleRate = int.Parse((string)_sr.SelectedItem!);
        s.SwapIq = _swap.Checked; s.AutoConnect = _auto.Checked;
        s.CwBandwidthHz = (int)_cwBw.Value; s.RttyBandwidthHz = (int)_ryBw.Value;
        s.MinSnrDb = (double)_minSnr.Value; s.GhostFilter = _ghost.SelectedIndex;
        s.SplitOffsetHz = (int)_offset.Value; s.SpanHz = (int)_span.Value;
        s.MaxChannels = (int)_maxCh.Value; s.LingerSec = (int)_linger.Value;
        s.CallRepeats = (int)_repeats.Value; s.DuplicateCallHz = (int)_dupHz.Value; s.RttyReverse = _rttyRev.Checked;
        s.UseBandLimits = _limits.Checked; s.CwSegments = _cwSeg.Text.Trim(); s.RttySegments = _rySeg.Text.Trim();
        s.SendSpots = _spots.Checked; s.Spot5nn = _spot5.Checked; s.SpotLifetimeMin = (int)_life.Value;
        s.FlexSendSpots = _flexSpots.Checked; s.SpotSilenceSec = (int)_silence.Value;
        s.ShowSplitMarkers = _markers.Checked;
        s.MarkerStart = _mStart.Text.Trim().Length > 0 ? _mStart.Text.Trim() : "[";
        s.MarkerEnd = _mEnd.Text.Trim().Length > 0 ? _mEnd.Text.Trim() : "]";
        s.TelnetEnabled = _telnet.Checked; s.TelnetPort = (int)_tPort.Value;
        s.TelnetSpotter = _tSpotter.Text.Trim().Length > 0 ? _tSpotter.Text.Trim().ToUpperInvariant() : "JNRSKM-#";
        s.TelnetAllowRemote = _tRemote.Checked;
        s.UseMaster = _useMaster.Checked; s.OnlyMasterCalls = _onlyMaster.Checked;
        s.MasterUrl = _mUrl.Text.Trim().Length > 0 ? _mUrl.Text.Trim() : MasterDb.DefaultUrl;
        s.MasterPath = _mPath.Text.Trim(); s.MasterAutoUpdateDays = (int)_mAuto.Value;
        string newLang = _lang.SelectedIndex == 1 ? "it" : _lang.SelectedIndex == 2 ? "en" : "";
        if (newLang != s.Language)
        {
            s.Language = newLang;
            MessageBox.Show(this, L.T("Riavviare JNR_SKM per cambiare lingua."), "JNR_SKM", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        s.FiveNnHoldSec = (int)_hold5.Value; s.Beep5nn = _beep.Checked; s.FontSize = (float)_font.Value;
    }

    private void ShowMasterStatus(MasterDb? db)
    {
        _mStatus.Text = db == null
            ? L.T("Nessun database caricato. Premere \"Scarica ora\" oppure caricare il MASTER.DTA di N1MM/Log4OM.")
            : L.F("Caricato: {0:N0} nominativi — {1} ({2:dd/MM/yyyy})", db.Count, db.Source, db.FileDate);
    }

    private async Task Download()
    {
        string url = _mUrl.Text.Trim().Length > 0 ? _mUrl.Text.Trim() : MasterDb.DefaultUrl;
        string path = _mPath.Text.Trim().Length > 0 ? _mPath.Text.Trim() : MasterDb.DefaultPath;
        _mDownload.Enabled = false;
        _mStatus.Text = L.T("Download in corso da ") + url + " …";
        try
        {
            NewMaster = await MasterDb.DownloadAsync(url, path);
            ShowMasterStatus(NewMaster);
        }
        catch (Exception ex)
        {
            _mStatus.Text = L.T("Download non riuscito: ") + ex.Message;
        }
        finally { _mDownload.Enabled = true; }
    }

    private void Browse()
    {
        using var d = new OpenFileDialog
        {
            Title = L.T("Seleziona MASTER.DTA o MASTER.SCP"),
            Filter = L.T("Super Check Partial (*.dta;*.scp)|*.dta;*.scp|Tutti i file (*.*)|*.*")
        };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var db = MasterDb.LoadFile(d.FileName);
        if (db == null) { _mStatus.Text = L.T("File non valido."); return; }
        _mPath.Text = d.FileName;
        NewMaster = db;
        ShowMasterStatus(db);
    }

    private static void SetColorButton(Button b, int argb)
    {
        var c = Color.FromArgb(argb);
        b.BackColor = c;
        b.ForeColor = c.GetBrightness() > 0.5f ? Color.Black : Color.White;
    }

    private int PickColor(Button b, int current)
    {
        using var d = new ColorDialog { Color = Color.FromArgb(current), FullOpen = true };
        if (d.ShowDialog(this) != DialogResult.OK) return current;
        int v = Color.FromArgb(255, d.Color).ToArgb();
        SetColorButton(b, v);
        return v;
    }
}
