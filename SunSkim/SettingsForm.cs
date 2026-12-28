using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SunSkim;

public sealed class SettingsForm : Form
{
    public AppSettings Result { get; }
    /// <summary>Set when MASTER.DTA was downloaded or loaded in this dialog.</summary>
    public MasterDb? NewMaster { get; private set; }
    /// <summary>Set when cty.dat was downloaded or loaded in this dialog.</summary>
    public CtyDb? NewCty { get; private set; }
    private readonly Func<CtyDb?> _currentCty;
    private readonly HashSet<string> _allowed = new(StringComparer.Ordinal);
    private readonly CheckBox _cFilter = Chk(L.T("Mostra e invia solo le stazioni dei country selezionati"));
    private readonly CheckBox _cUnknown = Chk(L.T("Mostra anche le stazioni senza nominativo"));
    private readonly TextBox _cSearch = new() { Width = 300, PlaceholderText = "" };
    private readonly CheckedListBox _cList = new() { Width = 600, Height = 320, CheckOnClick = true, IntegralHeight = false };
    private readonly Label _cCount = new() { AutoSize = true };
    private readonly Label _cStatus = new() { AutoSize = true, MaximumSize = new Size(600, 0) };
    private readonly Button _cDownload = new() { Text = L.T("Scarica ora"), AutoSize = true };
    private readonly Button _cBrowse = new() { Text = L.T("Carica file…"), AutoSize = true };
    private readonly Button _cNone = new() { Text = L.T("Nessuno"), AutoSize = true };
    private bool _filling;
    // operating mode
    private readonly RadioButton _modeDx = new() { Text = L.T("Nor/DXPed — spot cancellato dopo il silenzio impostato sotto; Split e 5NN attivi"), AutoSize = true };
    private readonly RadioButton _modeTest = new() { Text = L.T("TEST — solo chi chiama TEST / CQ / QRZ; Split e 5NN disattivati"), AutoSize = true };
    private readonly NumericUpDown _testWarn = Num(5, 600);
    private readonly NumericUpDown _testDel = Num(1, 600);
    // RBN
    private readonly CheckBox _rbnOn = Chk(L.T("Uscita per RBN Aggregator (il server telnet si comporta come CW Skimmer)"));
    private readonly TextBox _rbnCall = new() { Width = 120, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _rbnGrid = new() { Width = 90, CharacterCasing = CharacterCasing.Upper };
    private readonly CheckBox _rbnMaster = Chk(L.T("Invia a RBN solo i nominativi presenti in MASTER.DTA"));
    private readonly Button _clReconnect = new() { Text = L.T("Riconnetti"), AutoSize = true };
    private readonly Label _clNote = new() { AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.Firebrick };
    /// <summary>Called by "Riconnetti" with the values in the dialog (host, port, login, commands).</summary>
    public Action<string, int, string, string>? ReconnectCluster { get; set; }
    private readonly ComboBox _cPreset = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 230 };
    private readonly Button _cLoad = new() { Text = L.T("Richiama"), AutoSize = true };
    private readonly Button _cSave = new() { Text = L.T("Salva preset"), AutoSize = true };
    private readonly Button _cDelete = new() { Text = L.T("Elimina"), AutoSize = true };
    private SortedDictionary<string, List<string>> _presets = CountryPresets.Load();
    private string _presetName = "";
    private readonly TextBox _cUrl = new() { Width = 420 };
    private readonly NumericUpDown _cAuto = Num(0, 60);
    // cluster
    private readonly CheckBox _clOn = Chk(L.T("Collegati a un DX cluster e inoltra i suoi spot al server telnet"));
    private readonly TextBox _clHost = new() { Width = 220 };
    private readonly NumericUpDown _clPort = Num(1, 65535);
    private readonly TextBox _clLogin = new() { Width = 120, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _clCmds = new() { Width = 420 };
    private readonly CheckBox _clFilter = Chk(L.T("Applica il filtro country agli spot del cluster"));
    // updates
    private readonly CheckBox _upData = Chk(L.T("Verifica nuove versioni di MASTER.DTA e cty.dat e scaricale"));
    private readonly CheckBox _upProg = Chk(L.T("Verifica nuove release di JNR_SKM su GitHub"));
    private readonly Button _upNow = new() { Text = L.T("Verifica ora"), AutoSize = true };
    private readonly Label _upStatus = new() { AutoSize = true, MaximumSize = new Size(600, 0) };
    /// <summary>Set when "Verifica ora" found a newer program release.</summary>
    public UpdateChecker.Release? FoundRelease { get; private set; }

    private readonly Func<MasterDb?> _currentMaster;

    // connection
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly TextBox _fHost = new() { Width = 140 };
    private readonly NumericUpDown _fPort = Num(1, 65535);
    private readonly NumericUpDown _fUdp = Num(0, 65535);
    private readonly NumericUpDown _fDax = Num(1, 4);
    private readonly TextBox _sHost = new() { Width = 140 };
    private readonly NumericUpDown _sPort = Num(1, 65535);
    private readonly ComboBox _sBand = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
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
    private readonly ComboBox _cwEngine = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly NumericUpDown _deepMax = Num(1, 60);
    private readonly NumericUpDown _deepSnr = Num(0, 30);
    private readonly ComboBox _ghost = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly NumericUpDown _offset = Num(0, 5000);
    private readonly NumericUpDown _span = Num(0, 192000);
    private readonly NumericUpDown _maxCh = Num(1, 120);
    private readonly NumericUpDown _linger = Num(3, 600);
    private readonly NumericUpDown _repeats = Num(1, 3);
    private readonly NumericUpDown _dupHz = Num(0, 2000);
    private readonly CheckBox _rttyRev = Chk(L.T("RTTY invertito (mark = tono basso)"));
    private readonly CheckBox _limits = Chk(L.T("Applica limiti di banda (CW e RTTY solo nei rispettivi segmenti)"));
    private readonly TextBox _cwSeg = new() { Multiline = true, Width = 560, Height = 48, ScrollBars = ScrollBars.Vertical };
    private readonly TextBox _rySeg = new() { Multiline = true, Width = 560, Height = 48, ScrollBars = ScrollBars.Vertical };
    // spots / telnet / markers
    private readonly CheckBox _spots = Chk(L.T("Invia spot al SunSDR2 (TCI)"));
    private readonly CheckBox _spot5 = Chk(L.T("Spot evidenziato quando si decodifica 5NN"));
    private readonly NumericUpDown _life = Num(1, 120);
    private readonly CheckBox _flexSpots = Chk(L.T("Invia spot al panadapter SmartSDR (FlexRadio)"));
    private readonly NumericUpDown _silence = Num(0, 3600);
    private readonly CheckBox _markers = Chk(L.T("Mostra inizio/fine finestra split sul panadapter (solo con split attivo)"));
    private readonly TextBox _mStart = new() { Width = 50 };
    private readonly CheckBox _haOn = Chk(L.T("Attiva Ham Alert (avvisi sul telefono tramite Telegram)"));
    private readonly TextBox _haToken = new() { Width = 360, UseSystemPasswordChar = true };
    private readonly TextBox _haChat = new() { Width = 160 };
    private readonly Button _haFind = new() { Text = L.T("Trova chat id"), AutoSize = true };
    private readonly Button _haTest = new() { Text = L.T("Prova"), AutoSize = true };
    private readonly Label _haStatus = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = Color.DimGray };
    private readonly CheckBox _ha5s = Chk(L.T("5NN letto in una finestra slice"));
    private readonly CheckBox _ha5c = Chk(L.T("5NN letto dallo skimmer"));
    private readonly CheckBox _haW = Chk(L.T("Nominativo o prefisso della lista wanted"));
    private readonly TextBox _haWList = new() { Width = 360 };
    private readonly CheckBox _haLink = Chk(L.T("Radio o cluster scollegato"));
    private readonly CheckBox _haSlow = Chk(L.T("PC lento per DeepCW"));
    private readonly NumericUpDown _haGap = Num(1, 600);
    private readonly NumericUpDown _haQ = Num(1, 60);
    private readonly CheckBox _fiveMarks = Chk(L.T("Segna sul panadapter gli ultimi 3 5NN (verde = il più vecchio, giallo, rosso = il più recente)"));
    private readonly TextBox _fiveSym = new() { Width = 50 };
    private readonly NumericUpDown _fiveLife = Num(1, 60);
    private static readonly (string Name, string L, string R)[] TrendStyles =
    {
        ("\u25C4 \u25BA  (triangoli)", "\u25C4", "\u25BA"),
        ("<--  -->  (frecce singole)", "<--", "-->"),
        ("\u21D0  \u21D2  (frecce doppie)", "\u21D0", "\u21D2"),
        ("\u27BD  \u27BD  (frecce con piuma)", "\u27BD", "\u27BD"),
    };
    private readonly ComboBox _trendStyle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly CheckBox _marksRadio = Chk(L.T("Invia i 5NN anche al panadapter della radio (experimental)"));
    private readonly CheckBox _trendRadio = Chk(L.T("Invia la Trend Bar anche al panadapter della radio (experimental)"));
    private readonly TextBox _trendL = new() { Width = 50 };
    private readonly TextBox _trendR = new() { Width = 50 };
    private readonly NumericUpDown _spot5s = Num(5, 600);
    private readonly NumericUpDown _fiveSize = Num(6, 60);
    private readonly NumericUpDown _trendSize = Num(6, 60);
    private readonly CheckBox _trendBar = Chk(L.T("Trend Bar: freccia rossa accanto al VFO B verso dove risponde il DX (solo con split)"));
    private readonly TextBox _mEnd = new() { Width = 50 };
    private readonly Button _cMark = new() { Text = L.T("Colore"), Width = 70 };
    private readonly Button _cTrend = new() { Text = L.T("Colore"), Width = 70 };
    private readonly CheckBox _telnet = Chk(L.T("Server Telnet per log esterni (Log4OM, N1MM, …)"));
    private readonly NumericUpDown _tPort = Num(1, 65535);
    private readonly TextBox _tSpotter = new() { Width = 120 };
    private readonly CheckBox _tRemote = Chk(L.T("Accetta connessioni da altri PC della rete"));
    // master
    private readonly CheckBox _useMaster = Chk(L.T("Usa MASTER.DTA: nominativo noto = confermato subito"));
    private readonly CheckBox _onlyMaster = Chk(L.T("Spot solo per nominativi presenti in MASTER.DTA"));
    private readonly TextBox _mUrl = new() { Width = 420 };
    private readonly TextBox _mPath = new() { Width = 420 };
    private readonly NumericUpDown _mAuto = Num(0, 60);
    private readonly Label _mStatus = new() { AutoSize = true, MaximumSize = new Size(600, 0) };
    private readonly Button _mDownload = new() { Text = L.T("Scarica ora"), AutoSize = true };
    private readonly Button _mBrowse = new() { Text = L.T("Carica file…"), AutoSize = true };
    // display
    private readonly NumericUpDown _hold5 = Num(3, 300);
    private readonly ComboBox _menuStyle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _beep = Chk(L.T("Avviso sonoro su 5NN"));
    private readonly NumericUpDown _font = new() { Minimum = 7, Maximum = 24, DecimalPlaces = 1, Increment = 0.5m, Width = 90 };
    private readonly Button _cCw = new() { Text = "CW", Width = 70 };
    private readonly Button _cRy = new() { Text = "RTTY", Width = 70 };
    private readonly Button _c5 = new() { Text = "5NN", Width = 70 };

    private static NumericUpDown Num(decimal min, decimal max) => new() { Minimum = min, Maximum = max, Width = 90 };
    private static CheckBox Chk(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(3, 4, 3, 2) };

    public SettingsForm(AppSettings current, Func<MasterDb?> currentMaster, Func<CtyDb?>? currentCty = null)
    {
        Result = current.Clone();
        _currentMaster = currentMaster;
        _currentCty = currentCty ?? (() => null);
        Text = L.T("JNR_SKM - Impostazioni") + (AppSettings.Session > 1 ? L.F(" (sessione {0})", AppSettings.Session) : "");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(680, 620);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(Page(L.T("Decodifica"), t =>
        {
            Header(t, L.T("Decodificatore CW"));
            _cwEngine.Items.AddRange(new object[] { L.T("Classico"), L.T("DeepCW (rete neurale)") });
            Row(t, L.T("Motore di decodifica CW"), _cwEngine);
            Row(t, L.T("Canali DeepCW contemporanei (gli altri usano il classico)"), _deepMax);
            Row(t, L.T("Soglia DeepCW finestre slice (dB sopra il rumore)"), _deepSnr);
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
        tabs.TabPages.Add(Page("Spot", t =>
        {
            Header(t, L.T("Modalità operativa"));
            Full(t, _modeDx);
            Full(t, _modeTest);
            Row(t, L.T("TEST: bordo bianco dopo (s di silenzio)"), _testWarn);
            Row(t, L.T("TEST: cancella dopo altri (s)"), _testDel);
            Header(t, L.T("Spot sulla radio"));
            _spots.Text = L.T("Invia spot alla radio (SunSDR2 via TCI / FlexRadio)");
            Full(t, _spots);
            Full(t, _flexSpots);
            Full(t, _spot5);
            Row(t, L.T("Durata massima spot (minuti)"), _life);
            Row(t, L.T("Nor/DXPed: cancella spot se il nominativo tace da (s, 0 = mai)"), _silence);
            Header(t, L.T("Finestra split sul panadapter"));
            Full(t, _markers);
            var mk = new FlowLayoutPanel { AutoSize = true };
            mk.Controls.AddRange(new Control[] { new Label { Text = L.T("inizio"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _mStart,
                new Label { Text = L.T("fine"), AutoSize = true, Margin = new Padding(8, 6, 3, 3) }, _mEnd, _cMark });
            Row(t, L.T("Caratteri"), mk);
            Full(t, _fiveMarks);
            Row(t, L.T("Simbolo del 5NN (a scelta)"), _fiveSym);
            Row(t, L.T("I segni dei 5NN durano (minuti)"), _fiveLife);
            Full(t, _trendBar);
            var tb = new FlowLayoutPanel { AutoSize = true };
            tb.Controls.AddRange(new Control[] { new Label { Text = L.T("sinistra"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _trendL,
                new Label { Text = L.T("destra"), AutoSize = true, Margin = new Padding(8, 6, 3, 3) }, _trendR });
            foreach (var ts in TrendStyles) _trendStyle.Items.Add(L.T(ts.Name));
            _trendStyle.Items.Add(L.T("Personalizzato (i due campi qui sotto)"));
            _trendStyle.SelectedIndexChanged += (_, _) =>
            {
                int i = _trendStyle.SelectedIndex;
                if (i >= 0 && i < TrendStyles.Length) { _trendL.Text = TrendStyles[i].L; _trendR.Text = TrendStyles[i].R; }
            };
            Row(t, L.T("Stile delle frecce della Trend Bar"), _trendStyle);
            Row(t, L.T("Simboli della Trend Bar (a scelta)"), tb);
            Row(t, L.T("Colore delle frecce della Trend Bar"), _cTrend);
            Full(t, _marksRadio);
            Full(t, _trendRadio);
            Row(t, L.T("Dimensione dei simboli 5NN sul waterfall (pt)"), _fiveSize);
            Row(t, L.T("Dimensione della Trend Bar sul waterfall (pt)"), _trendSize);
            Row(t, L.T("Lo spot 5NN sulla radio e l'avviso 5NN spariscono dopo (secondi) o quando ne arriva uno più recente"), _spot5s);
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
        tabs.TabPages.Add(Page(L.T("Filtro country"), t =>
        {
            Header(t, L.T("Filtro country (DXCC, file cty.dat)"));
            Full(t, _cFilter);
            Full(t, _cUnknown);
            var pr = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            pr.Controls.AddRange(new Control[] { _cPreset, _cLoad, _cSave, _cDelete });
            Row(t, L.T("Preset"), pr);
            Row(t, L.T("Cerca"), _cSearch);
            Full(t, _cList);
            var cb = new FlowLayoutPanel { AutoSize = true };
            cb.Controls.AddRange(new Control[] { _cNone, _cCount });
            Full(t, cb);
            var db = new FlowLayoutPanel { AutoSize = true };
            db.Controls.AddRange(new Control[] { _cDownload, _cBrowse });
            Full(t, db);
            Row(t, L.T("URL download"), _cUrl);
            Row(t, L.T("Aggiorna automaticamente ogni (giorni, 0 = mai)"), _cAuto);
            Full(t, _cStatus);
        }));
        tabs.TabPages.Add(Page("Cluster", t =>
        {
            Header(t, L.T("DX cluster telnet esterno"));
            Full(t, _clOn);
            Row(t, "Host", _clHost);
            Row(t, L.T("Porta"), _clPort);
            Row(t, L.T("Nominativo di login"), _clLogin);
            Row(t, L.T("Comandi dopo il login (separati da ;)"), _clCmds);
            Full(t, _clFilter);
            Full(t, _clReconnect);
            Full(t, _clNote);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("Gli spot del cluster vengono inviati ai client del server telnet (es. Log4OM) insieme a quelli dello skimmer. Il server telnet deve essere attivo.")
            });
            Header(t, L.T("Server Telnet (formato DX cluster)"));
            Full(t, _telnet);
            Row(t, L.T("Porta"), _tPort);
            Row(t, L.T("Nominativo spotter"), _tSpotter);
            Full(t, _tRemote);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("Log4OM: Cluster → aggiungi un nodo con indirizzo 127.0.0.1 e la porta indicata. ") +
                       L.T("Il server chiede 'login:' e accetta qualsiasi nominativo.")
            });
            Header(t, "RBN (Reverse Beacon Network)");
            Full(t, _rbnOn);
            Row(t, L.T("Nominativo del nodo RBN"), _rbnCall);
            Row(t, L.T("Locatore (obbligatorio, es. JN54AB)"), _rbnGrid);
            Full(t, _rbnMaster);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("Installare RBN Aggregator e collegarlo a 127.0.0.1 sulla porta telnet indicata sopra. Vengono inviati solo i nominativi decodificati e confermati, con spotter NOMINATIVO-#. Con RBN attivo il DX cluster esterno è disattivato. Servono orologio del PC sincronizzato e radio calibrata.")
            });
            Header(t, "Ham Alert");
            Full(t, _haOn);
            Row(t, L.T("Token del bot (da @BotFather)"), _haToken);
            var cid = new FlowLayoutPanel { AutoSize = true };
            cid.Controls.AddRange(new Control[] { _haChat, _haFind, _haTest });
            Row(t, L.T("Chat id"), cid);
            Full(t, _haStatus);
            Header(t, L.T("Avvisi da inviare"));
            Full(t, _ha5s); Full(t, _ha5c); Full(t, _haW);
            Row(t, L.T("Lista wanted (nominativi o prefissi, separati da virgola)"), _haWList);
            Full(t, _haLink); Full(t, _haSlow);
            Header(t, L.T("Frequenza di invio"));
            Row(t, L.T("Pausa minima tra due messaggi (secondi)"), _haGap);
            Row(t, L.T("Se manca la rete, riprova per (minuti)"), _haQ);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("Guida: in Telegram apri @BotFather, scrivi /newbot e copia il token. Poi scrivi un messaggio al tuo bot, premi 'Trova chat id' e 'Prova'. Il token è una chiave: non condividerlo.")
            });
        }));
        tabs.TabPages.Add(Page(L.T("Visualizzazione"), t =>
        {
            _lang.Items.AddRange(new object[] { L.T("Automatica (Windows / installazione)"), "Italiano", "English" });
            Row(t, L.T("Lingua") + " / Language", _lang);
            Row(t, L.T("Stile del menu"), _menuStyle);
            Row(t, L.T("Evidenziazione 5NN (s)"), _hold5);
            Full(t, _beep);
            Row(t, L.T("Dimensione carattere"), _font);
            var colors = new FlowLayoutPanel { AutoSize = true };
            colors.Controls.AddRange(new Control[] { _cCw, _cRy, _c5 });
            Row(t, L.T("Colori"), colors);
        }));
        tabs.TabPages.Add(Page(L.T("Connessione"), t =>
        {
            Header(t, L.T("Sorgente del flusso IQ"));
            _source.Items.AddRange(new object[] { "TCI — SunSDR2 / ExpertSDR3", "SmartSDR — FlexRadio (DAX IQ)", "SDRconnect — SDRplay (WebSocket)" });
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
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("In SmartSDR assegnare il canale DAX IQ scelto al panadapter da decodificare (menu DAX del panadapter). ") +
                       L.T("Lo split è attivo quando la trasmissione è sulla slice B dello stesso panadapter (VFO A = slice A, VFO B = slice TX).")
            });
            Header(t, "SDRconnect (SDRplay)");
            Row(t, "Host", _sHost);
            Row(t, L.T("Porta WebSocket"), _sPort);
            _sBand.Items.AddRange(new object[] { "48 kHz", "96 kHz", "192 kHz", "384 kHz" });
            Row(t, L.T("Banda decodificata"), _sBand);
            Full(t, new Label
            {
                AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray,
                Text = L.T("In SDRconnect (1.0.6 o successiva) premere Start e abilitare il WebSocket server (porta 5454) e il Full IQ. ") +
                       L.T("JNR_SKM decodifica la banda scelta attorno al VFO e la segue quando il VFO si avvicina al bordo. Con SDRconnect non c'è split e gli spot non appaiono sul suo waterfall.")
            });
            Header(t, L.T("Comune"));
            Row(t, L.T("Campionamento IQ"), _sr);
            Full(t, _swap);
            Full(t, _auto);
        }));
        tabs.TabPages.Add(Page(L.T("Aggiornamenti"), t =>
        {
            Header(t, L.T("Aggiornamenti"));
            Full(t, _upData);
            Full(t, _upProg);
            Full(t, _upNow);
            Full(t, _upStatus);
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
        _haFind.Click += async (_, _) =>
        {
            string tok = _haToken.Text.Trim();
            _haStatus.Text = "…";
            var (id, err) = await HamAlert.FindChatIdAsync(tok);
            if (id != null) { _haChat.Text = id; _haStatus.Text = L.T("Chat id trovato."); }
            else _haStatus.Text = L.T("Chat id non trovato: scrivi prima un messaggio al bot. ") + err;
        };
        _haTest.Click += async (_, _) =>
        {
            _haStatus.Text = "…";
            var (ok, err) = await HamAlert.SendTelegramAsync(_haToken.Text.Trim(), _haChat.Text.Trim(), "JNR_SKM: Ham Alert OK \u2714", default);
            _haStatus.Text = ok ? L.T("Messaggio di prova inviato: controlla Telegram.") : L.T("Invio non riuscito: ") + err;
        };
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
        _source.SelectedIndex = s.Source == "Flex" ? 1 : s.Source == "SdrConnect" ? 2 : 0;
        _sHost.Text = s.SdrcHost; _sPort.Value = Clamp(s.SdrcPort, _sPort);
        _sBand.SelectedIndex = s.SdrcIqKHz switch { <= 48 => 0, <= 96 => 1, <= 192 => 2, _ => 3 };
        _fHost.Text = s.FlexHost; _fPort.Value = Clamp(s.FlexPort, _fPort); _fUdp.Value = Clamp(s.FlexUdpPort, _fUdp);
        _fDax.Value = Clamp(s.FlexDaxIqChannel, _fDax);
        _host.Text = s.Host; _port.Value = Clamp(s.Port, _port); _rx.Value = Clamp(s.Receiver, _rx);
        _sr.SelectedItem = s.IqSampleRate.ToString(); if (_sr.SelectedIndex < 0) _sr.SelectedIndex = 0;
        _swap.Checked = s.SwapIq; _auto.Checked = s.AutoConnect;
        _cwBw.Value = Clamp(s.CwBandwidthHz, _cwBw); _ryBw.Value = Clamp(s.RttyBandwidthHz, _ryBw);
        _cwEngine.SelectedIndex = s.UseDeepCw ? 1 : 0; _deepMax.Value = Clamp(s.DeepCwMaxChannels, _deepMax); _deepSnr.Value = Clamp(s.DeepCwMinSnrDb, _deepSnr);
        _minSnr.Value = Clamp(s.MinSnrDb, _minSnr); _ghost.SelectedIndex = Math.Clamp(s.GhostFilter, 0, 2);
        _offset.Value = Clamp(s.SplitOffsetHz, _offset); _span.Value = Clamp(s.SpanHz, _span);
        _maxCh.Value = Clamp(s.MaxChannels, _maxCh); _linger.Value = Clamp(s.LingerSec, _linger);
        _repeats.Value = Clamp(s.CallRepeats, _repeats); _dupHz.Value = Clamp(s.DuplicateCallHz, _dupHz); _rttyRev.Checked = s.RttyReverse;
        _limits.Checked = s.UseBandLimits; _cwSeg.Text = s.CwSegments; _rySeg.Text = s.RttySegments;
        _spots.Checked = s.SendSpots; _spot5.Checked = s.Spot5nn; _life.Value = Clamp(s.SpotLifetimeMin, _life);
        _flexSpots.Checked = s.FlexSendSpots; _silence.Value = Clamp(s.SpotSilenceSec, _silence);
        _haOn.Checked = s.HamAlertEnabled; _haToken.Text = s.HamAlertToken; _haChat.Text = s.HamAlertChatId;
        _ha5s.Checked = s.HamAlert5nnSlice; _ha5c.Checked = s.HamAlert5nnChannel; _haW.Checked = s.HamAlertWanted; _haWList.Text = s.HamAlertWantedList;
        _haLink.Checked = s.HamAlertLink; _haSlow.Checked = s.HamAlertSlow;
        _haGap.Value = Clamp(s.HamAlertMinIntervalSec, _haGap); _haQ.Value = Clamp(s.HamAlertQueueMin, _haQ);
        _fiveMarks.Checked = s.ShowFiveNnMarks; _fiveSym.Text = s.FiveNnSymbol; _fiveLife.Value = Clamp(s.FiveNnLifeMin, _fiveLife); _trendBar.Checked = s.TrendBar; _marksRadio.Checked = s.MarksToRadio; _trendRadio.Checked = s.TrendToRadio; _trendL.Text = s.TrendSymbolLeft; _trendR.Text = s.TrendSymbolRight;
        int tsel = TrendStyles.Length;
        for (int i = 0; i < TrendStyles.Length; i++) if (TrendStyles[i].L == s.TrendSymbolLeft && TrendStyles[i].R == s.TrendSymbolRight) tsel = i;
        _trendStyle.SelectedIndex = tsel;
        _trendL.Text = s.TrendSymbolLeft; _trendR.Text = s.TrendSymbolRight; _spot5s.Value = Clamp(s.Spot5nnSec, _spot5s); _fiveSize.Value = Clamp(s.FiveNnFontSize, _fiveSize); _trendSize.Value = Clamp(s.TrendFontSize, _trendSize);
        _markers.Checked = s.ShowSplitMarkers; _mStart.Text = s.MarkerStart; _mEnd.Text = s.MarkerEnd;
        _telnet.Checked = s.TelnetEnabled; _tPort.Value = Clamp(s.TelnetPort, _tPort); _tSpotter.Text = s.TelnetSpotter;
        _tRemote.Checked = s.TelnetAllowRemote;
        _useMaster.Checked = s.UseMaster; _onlyMaster.Checked = s.OnlyMasterCalls; _mUrl.Text = s.MasterUrl;
        _mPath.Text = s.MasterPath; _mAuto.Value = Clamp(s.MasterAutoUpdateDays, _mAuto);
        _lang.SelectedIndex = s.Language == "it" ? 1 : s.Language == "en" ? 2 : 0;
        _menuStyle.Items.AddRange(new object[] { L.T("Colonne laterali"), L.T("A scomparsa (in alto)") });
        _menuStyle.SelectedIndex = string.Equals(s.MenuStyle, "BAR", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _hold5.Value = Clamp(s.FiveNnHoldSec, _hold5); _beep.Checked = s.Beep5nn; _font.Value = Clamp(s.FontSize, _font);
        SetColorButton(_cCw, s.ColorCw); SetColorButton(_cRy, s.ColorRtty); SetColorButton(_c5, s.Color5nn); SetColorButton(_cMark, s.ColorMarker); SetColorButton(_cTrend, s.TrendColor);
        _cCw.Click += (_, _) => s.ColorCw = PickColor(_cCw, s.ColorCw);
        _cRy.Click += (_, _) => s.ColorRtty = PickColor(_cRy, s.ColorRtty);
        _c5.Click += (_, _) => s.Color5nn = PickColor(_c5, s.Color5nn);
        _cMark.Click += (_, _) => s.ColorMarker = PickColor(_cMark, s.ColorMarker);
        _cTrend.Click += (_, _) => s.TrendColor = PickColor(_cTrend, s.TrendColor);
        ShowMasterStatus(_currentMaster());
        _cFilter.Checked = s.CountryFilter; _cUnknown.Checked = s.ShowUnknownCountry;
        _cUrl.Text = s.CtyUrl; _cAuto.Value = Clamp(s.CtyAutoUpdateDays, _cAuto);
        _clOn.Checked = s.ClusterEnabled; _clHost.Text = s.ClusterHost; _clPort.Value = Clamp(s.ClusterPort, _clPort);
        _clLogin.Text = s.ClusterLogin; _clCmds.Text = s.ClusterCommands; _clFilter.Checked = s.ClusterUseCountryFilter;
        _upData.Checked = s.CheckDataUpdates; _upProg.Checked = s.CheckProgramUpdates;
        _modeTest.Checked = s.IsTest; _modeDx.Checked = !s.IsTest;
        _testWarn.Value = Clamp(s.TestWarnSec, _testWarn); _testDel.Value = Clamp(s.TestDeleteSec, _testDel);
        _rbnOn.Checked = s.RbnEnabled; _rbnCall.Text = s.RbnCall; _rbnGrid.Text = s.RbnGrid; _rbnMaster.Checked = s.RbnOnlyMaster;
        void RbnLock()
        {
            // with RBN on, the external cluster cannot be used
            bool rbn = _rbnOn.Checked;
            if (rbn) _clOn.Checked = false;
            _clOn.Enabled = !rbn; _clReconnect.Enabled = !rbn;
            _clNote.Text = rbn ? L.T("Con l'uscita RBN attiva il DX cluster esterno non è disponibile.") : "";
            _rbnCall.Enabled = rbn; _rbnGrid.Enabled = rbn; _rbnMaster.Enabled = rbn;
        }
        RbnLock();
        _rbnOn.CheckedChanged += (_, _) => RbnLock();
        void ModeLock() { _testWarn.Enabled = _testDel.Enabled = _modeTest.Checked; _silence.Enabled = _modeDx.Checked; }
        ModeLock();
        _modeTest.CheckedChanged += (_, _) => ModeLock();
        _clReconnect.Click += (_, _) =>
        {
            if (_clHost.Text.Trim().Length == 0 || _clLogin.Text.Trim().Length == 0) { _clNote.Text = L.T("Inserire host e nominativo di login."); return; }
            _clOn.Checked = true;
            ReconnectCluster?.Invoke(_clHost.Text.Trim(), (int)_clPort.Value, _clLogin.Text.Trim(), _clCmds.Text.Trim());
            _clNote.Text = L.F("Riconnessione a {0}:{1} …", _clHost.Text.Trim(), (int)_clPort.Value);
        };
        _upNow.Click += async (_, _) => await CheckNow();
        foreach (var c in s.AllowedCountries) _allowed.Add(c);
        FillCountries();
        _cSearch.TextChanged += (_, _) => FillCountries();
        _cList.ItemCheck += (_, e) =>
        {
            if (_filling) return;
            if (_cList.Items[e.Index] is CtyDb.Entity en)
            {
                if (e.NewValue == CheckState.Checked) _allowed.Add(en.Name); else _allowed.Remove(en.Name);
            }
            BeginInvoke(new Action(UpdateCount));
        };
        _cNone.Click += (_, _) => { _allowed.Clear(); FillCountries(); };
        _presetName = s.CountryPresetName;
        FillPresets(_presetName);
        _cLoad.Click += (_, _) => LoadPreset();
        _cPreset.SelectionChangeCommitted += (_, _) => BeginInvoke(new Action(LoadPreset));
        _cSave.Click += (_, _) => SavePreset();
        _cDelete.Click += (_, _) => DeletePreset();
        var ptip = new ToolTip();
        ptip.SetToolTip(_cPreset, L.T("Scegli un preset, oppure scrivi un nome nuovo e premi Salva preset"));
        ptip.SetToolTip(_cSave, L.T("Salva i country spuntati con il nome scritto a sinistra (stesso nome = modifica il preset)"));
        _cDownload.Click += async (_, _) => await DownloadCty();
        _cBrowse.Click += (_, _) => BrowseCty();
    }

    private void StoreValues()
    {
        var s = Result;
        s.Source = _source.SelectedIndex switch { 1 => "Flex", 2 => "SdrConnect", _ => "Tci" };
        s.SdrcHost = _sHost.Text.Trim().Length > 0 ? _sHost.Text.Trim() : "127.0.0.1"; s.SdrcPort = (int)_sPort.Value;
        s.SdrcIqKHz = _sBand.SelectedIndex switch { 0 => 48, 1 => 96, 3 => 384, _ => 192 };
        s.FlexHost = _fHost.Text.Trim(); s.FlexPort = (int)_fPort.Value; s.FlexUdpPort = (int)_fUdp.Value;
        s.FlexDaxIqChannel = (int)_fDax.Value;
        s.Host = _host.Text.Trim().Length > 0 ? _host.Text.Trim() : "127.0.0.1";
        s.Port = (int)_port.Value; s.Receiver = (int)_rx.Value;
        s.IqSampleRate = int.Parse((string)_sr.SelectedItem!);
        s.SwapIq = _swap.Checked; s.AutoConnect = _auto.Checked;
        s.CwBandwidthHz = (int)_cwBw.Value; s.RttyBandwidthHz = (int)_ryBw.Value;
        s.UseDeepCw = _cwEngine.SelectedIndex == 1; s.DeepCwMaxChannels = (int)_deepMax.Value; s.DeepCwMinSnrDb = (int)_deepSnr.Value;
        s.MinSnrDb = (double)_minSnr.Value; s.GhostFilter = _ghost.SelectedIndex;
        s.SplitOffsetHz = (int)_offset.Value; s.SpanHz = (int)_span.Value;
        s.MaxChannels = (int)_maxCh.Value; s.LingerSec = (int)_linger.Value;
        s.CallRepeats = (int)_repeats.Value; s.DuplicateCallHz = (int)_dupHz.Value; s.RttyReverse = _rttyRev.Checked;
        s.UseBandLimits = _limits.Checked; s.CwSegments = _cwSeg.Text.Trim(); s.RttySegments = _rySeg.Text.Trim();
        s.SendSpots = _spots.Checked; s.Spot5nn = _spot5.Checked; s.SpotLifetimeMin = (int)_life.Value;
        s.FlexSendSpots = _flexSpots.Checked; s.SpotSilenceSec = (int)_silence.Value;
        s.HamAlertEnabled = _haOn.Checked; s.HamAlertToken = _haToken.Text.Trim(); s.HamAlertChatId = _haChat.Text.Trim();
        s.HamAlert5nnSlice = _ha5s.Checked; s.HamAlert5nnChannel = _ha5c.Checked; s.HamAlertWanted = _haW.Checked; s.HamAlertWantedList = _haWList.Text.Trim();
        s.HamAlertLink = _haLink.Checked; s.HamAlertSlow = _haSlow.Checked;
        s.HamAlertMinIntervalSec = (int)_haGap.Value; s.HamAlertQueueMin = (int)_haQ.Value;
        s.ShowFiveNnMarks = _fiveMarks.Checked; s.FiveNnSymbol = _fiveSym.Text.Trim().Length > 0 ? _fiveSym.Text.Trim() : "\u25BC";
        s.FiveNnLifeMin = (int)_fiveLife.Value; s.TrendBar = _trendBar.Checked; s.MarksToRadio = _marksRadio.Checked; s.TrendToRadio = _trendRadio.Checked; s.TrendSymbolLeft = _trendL.Text.Trim().Length > 0 ? _trendL.Text.Trim() : "\u25C4"; s.TrendSymbolRight = _trendR.Text.Trim().Length > 0 ? _trendR.Text.Trim() : "\u25BA"; s.Spot5nnSec = (int)_spot5s.Value; s.FiveNnFontSize = (int)_fiveSize.Value; s.TrendFontSize = (int)_trendSize.Value;
        s.ShowSplitMarkers = _markers.Checked;
        s.MarkerStart = _mStart.Text.Trim().Length > 0 ? _mStart.Text.Trim() : "[";
        s.MarkerEnd = _mEnd.Text.Trim().Length > 0 ? _mEnd.Text.Trim() : "]";
        s.TelnetEnabled = _telnet.Checked; s.TelnetPort = (int)_tPort.Value;
        s.TelnetSpotter = _tSpotter.Text.Trim().Length > 0 ? _tSpotter.Text.Trim().ToUpperInvariant() : "JNRSKM-#";
        s.TelnetAllowRemote = _tRemote.Checked;
        s.UseMaster = _useMaster.Checked; s.OnlyMasterCalls = _onlyMaster.Checked;
        s.MasterUrl = _mUrl.Text.Trim().Length > 0 ? _mUrl.Text.Trim() : MasterDb.DefaultUrl;
        s.MasterPath = _mPath.Text.Trim(); s.MasterAutoUpdateDays = (int)_mAuto.Value;
        s.CountryFilter = _cFilter.Checked; s.ShowUnknownCountry = _cUnknown.Checked;
        s.AllowedCountries = _allowed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        s.CountryPresetName = _presetName;
        s.CtyUrl = _cUrl.Text.Trim().Length > 0 ? _cUrl.Text.Trim() : CtyDb.DefaultUrl; s.CtyAutoUpdateDays = (int)_cAuto.Value;
        s.ClusterEnabled = _clOn.Checked; s.ClusterHost = _clHost.Text.Trim(); s.ClusterPort = (int)_clPort.Value;
        s.ClusterLogin = _clLogin.Text.Trim(); s.ClusterCommands = _clCmds.Text.Trim(); s.ClusterUseCountryFilter = _clFilter.Checked;
        s.CheckDataUpdates = _upData.Checked; s.CheckProgramUpdates = _upProg.Checked;
        s.OperatingMode = _modeTest.Checked ? "TEST" : "DXPED";
        s.TestWarnSec = (int)_testWarn.Value; s.TestDeleteSec = (int)_testDel.Value;
        s.RbnEnabled = _rbnOn.Checked; s.RbnCall = _rbnCall.Text.Trim().ToUpperInvariant(); s.RbnOnlyMaster = _rbnMaster.Checked; s.RbnGrid = _rbnGrid.Text.Trim().ToUpperInvariant();
        if (s.RbnEnabled) s.ClusterEnabled = false;
        s.MenuStyle = _menuStyle.SelectedIndex == 1 ? "BAR" : "SIDE";
        string newLang = _lang.SelectedIndex == 1 ? "it" : _lang.SelectedIndex == 2 ? "en" : "";
        if (newLang != s.Language)
        {
            s.Language = newLang;
            MessageBox.Show(this, L.T("Riavviare JNR_SKM per cambiare lingua."), "JNR_SKM", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        s.FiveNnHoldSec = (int)_hold5.Value; s.Beep5nn = _beep.Checked; s.FontSize = (float)_font.Value;
    }

    private CtyDb? Cty => NewCty ?? _currentCty();

    private void FillCountries()
    {
        _filling = true;
        _cList.BeginUpdate();
        _cList.Items.Clear();
        var db = Cty;
        string q = _cSearch.Text.Trim();
        if (db != null)
        {
            // selected countries first, then the rest
            var list = db.Entities.Where(e => q.Length == 0 || e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                              e.Prefix.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                                  .OrderBy(e => _allowed.Contains(e.Name) ? 0 : 1).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var e in list) _cList.Items.Add(e, _allowed.Contains(e.Name));
        }
        _cList.EndUpdate();
        _filling = false;
        UpdateCount();
        _cStatus.Text = db == null ? L.T("Nessun file cty.dat caricato.")
            : L.F("cty.dat: {0} country, versione {1} — {2}", db.Entities.Count, db.Version.Length > 0 ? db.Version : "?", db.Source);
    }

    private async Task CheckNow()
    {
        _upNow.Enabled = false;
        _upStatus.Text = L.T("Verifica in corso…");
        var sb = new System.Text.StringBuilder();
        try
        {
            var r = await UpdateChecker.LatestReleaseAsync();
            if (r == null) sb.AppendLine(L.T("JNR_SKM: nessuna release trovata"));
            else if (UpdateChecker.IsNewer(r.Version, MainForm.AppVersion()))
            { FoundRelease = r; sb.AppendLine(L.F("JNR_SKM: nuova versione V{0} disponibile (pulsante nella barra del menu)", r.Display)); }
            else sb.AppendLine(L.F("JNR_SKM: V{0} è l'ultima versione", MainForm.AppVersion()));
        }
        catch (Exception ex) { sb.AppendLine("JNR_SKM: " + L.T("verifica non riuscita: ") + ex.Message); }
        string mUrl = _mUrl.Text.Trim().Length > 0 ? _mUrl.Text.Trim() : MasterDb.DefaultUrl;
        string cUrl = _cUrl.Text.Trim().Length > 0 ? _cUrl.Text.Trim() : CtyDb.DefaultUrl;
        string mPath = _mPath.Text.Trim().Length > 0 ? _mPath.Text.Trim() : MasterDb.DefaultPath;
        foreach (var (name, url, path) in new[] { ("MASTER.DTA", mUrl, mPath), ("cty.dat", cUrl, CtyDb.DefaultPath) })
        {
            var n = await UpdateChecker.RemoteIsNewerAsync(url, path);
            sb.AppendLine(name + ": " + (n == true ? L.T("nuova versione disponibile (Scarica ora)") : n == false ? L.T("aggiornato") : L.T("il server non indica la data")));
        }
        _upStatus.Text = sb.ToString().TrimEnd();
        _upNow.Enabled = true;
    }

    private void FillPresets(string select)
    {
        _cPreset.Items.Clear();
        foreach (var k in _presets.Keys) _cPreset.Items.Add(k);
        _cPreset.Text = _presets.ContainsKey(select) ? select : "";
    }

    private void LoadPreset()
    {
        string name = _cPreset.Text.Trim();
        if (!_presets.TryGetValue(name, out var list)) { _cStatus.Text = L.T("Preset non trovato."); return; }
        _allowed.Clear();
        foreach (var c in list) _allowed.Add(c);
        _presetName = name;
        FillCountries();
        _cStatus.Text = L.F("Preset \"{0}\" richiamato: {1} country", name, list.Count);
    }

    private void SavePreset()
    {
        string name = _cPreset.Text.Trim();
        if (name.Length == 0) { _cStatus.Text = L.T("Scrivi un nome per il preset."); _cPreset.Focus(); return; }
        if (_allowed.Count == 0) { _cStatus.Text = L.T("Nessun country spuntato."); return; }
        if (_presets.ContainsKey(name) &&
            MessageBox.Show(this, L.F("Il preset \"{0}\" esiste già. Sostituirlo con la selezione attuale?", name), "JNR_SKM",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _presets[name] = _allowed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        try { CountryPresets.Save(_presets); } catch (Exception ex) { _cStatus.Text = ex.Message; return; }
        _presetName = name;
        FillPresets(name);
        _cStatus.Text = L.F("Preset \"{0}\" salvato: {1} country", name, _allowed.Count);
    }

    private void DeletePreset()
    {
        string name = _cPreset.Text.Trim();
        if (!_presets.ContainsKey(name)) return;
        if (MessageBox.Show(this, L.F("Eliminare il preset \"{0}\"?", name), "JNR_SKM", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _presets.Remove(name);
        try { CountryPresets.Save(_presets); } catch { }
        if (_presetName == name) _presetName = "";
        FillPresets("");
        _cStatus.Text = L.F("Preset \"{0}\" eliminato", name);
    }

    private void UpdateCount() => _cCount.Text = L.F("{0} country selezionati", _allowed.Count);

    private async Task DownloadCty()
    {
        _cDownload.Enabled = false;
        string url = _cUrl.Text.Trim().Length > 0 ? _cUrl.Text.Trim() : CtyDb.DefaultUrl;
        _cStatus.Text = L.T("Download in corso da ") + url + " …";
        try { NewCty = await CtyDb.DownloadAsync(url, CtyDb.DefaultPath); FillCountries(); }
        catch (Exception ex) { _cStatus.Text = L.T("Download non riuscito: ") + ex.Message; }
        finally { _cDownload.Enabled = true; }
    }

    private void BrowseCty()
    {
        using var d = new OpenFileDialog { Title = "cty.dat", Filter = "cty.dat|cty.dat;*.dat|*.*|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var db = CtyDb.LoadFile(d.FileName);
        if (db == null) { _cStatus.Text = L.T("File non valido."); return; }
        try { File.Copy(d.FileName, CtyDb.DefaultPath, true); } catch { }
        NewCty = db;
        FillCountries();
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
