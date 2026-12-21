using System;
using System.Drawing;
using System.Windows.Forms;

namespace SunSkim;

public sealed class SettingsForm : Form
{
    public AppSettings Result { get; }

    private readonly TextBox _host = new() { Width = 140 };
    private readonly NumericUpDown _port = Num(1, 65535, 0);
    private readonly NumericUpDown _rx = Num(0, 1, 0);
    private readonly ComboBox _sr = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox _swap = new() { Text = "Inverti I/Q (se le frequenze risultano speculari)", AutoSize = true };
    private readonly CheckBox _auto = new() { Text = "Connetti all'avvio", AutoSize = true };
    private readonly NumericUpDown _offset = Num(0, 5000, 0);
    private readonly NumericUpDown _span = Num(0, 192000, 0);
    private readonly NumericUpDown _maxCh = Num(1, 120, 0);
    private readonly NumericUpDown _linger = Num(3, 600, 0);
    private readonly NumericUpDown _repeats = Num(1, 3, 0);
    private readonly CheckBox _rttyRev = new() { Text = "RTTY invertito (mark = tono basso)", AutoSize = true };
    private readonly CheckBox _spots = new() { Text = "Invia spot al SunSDR2 (TCI)", AutoSize = true };
    private readonly CheckBox _spot5 = new() { Text = "Spot evidenziato quando si decodifica 5NN", AutoSize = true };
    private readonly NumericUpDown _life = Num(1, 120, 0);
    private readonly NumericUpDown _hold5 = Num(3, 300, 0);
    private readonly CheckBox _beep = new() { Text = "Avviso sonoro su 5NN", AutoSize = true };
    private readonly NumericUpDown _font = Num(7, 20, 1);
    private readonly Button _cCw = new() { Text = "CW", Width = 70 };
    private readonly Button _cRy = new() { Text = "RTTY", Width = 70 };
    private readonly Button _c5 = new() { Text = "5NN", Width = 70 };

    private static NumericUpDown Num(decimal min, decimal max, int dec) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = 90, Increment = dec > 0 ? 0.5m : 1 };

    public SettingsForm(AppSettings current)
    {
        Result = current.Clone();
        Text = "SunSkim - Impostazioni";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9f);

        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(10), Dock = DockStyle.Fill };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 3) });
            t.Controls.Add(c);
        }
        void Full(Control c) { t.Controls.Add(c); t.SetColumnSpan(c, 2); }
        void Header(string s) => Full(new Label { Text = s, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 10, 3, 3) });

        Header("Connessione TCI (ExpertSDR3)");
        Row("Host", _host);
        Row("Porta", _port);
        Row("Ricevitore (TRX)", _rx);
        _sr.Items.AddRange(new object[] { "48000", "96000", "192000" });
        Row("Frequenza campionamento IQ", _sr);
        Full(_swap);
        Full(_auto);

        Header("Decodifica");
        Row("Inizio finestra split sopra VFO A (Hz)", _offset);
        Row("Ampiezza senza split (Hz, 0 = tutta la banda IQ)", _span);
        Row("Canali massimi", _maxCh);
        Row("Rimuovi stazione dopo (s) senza segnale", _linger);
        Row("Ripetizioni per confermare nominativo", _repeats);
        Full(_rttyRev);

        Header("Spot");
        Full(_spots);
        Full(_spot5);
        Row("Durata spot (minuti)", _life);

        Header("Visualizzazione");
        Row("Evidenziazione 5NN (s)", _hold5);
        Full(_beep);
        Row("Dimensione carattere", _font);
        var colors = new FlowLayoutPanel { AutoSize = true };
        colors.Controls.AddRange(new Control[] { _cCw, _cRy, _c5 });
        Row("Colori", colors);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Width = 90 };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        Full(buttons);
        AcceptButton = ok; CancelButton = cancel;
        Controls.Add(t);

        // load values
        var s = Result;
        _host.Text = s.Host; _port.Value = Math.Clamp(s.Port, 1, 65535); _rx.Value = Math.Clamp(s.Receiver, 0, 1);
        _sr.SelectedItem = s.IqSampleRate.ToString(); if (_sr.SelectedIndex < 0) _sr.SelectedIndex = 0;
        _swap.Checked = s.SwapIq; _auto.Checked = s.AutoConnect;
        _offset.Value = Math.Clamp(s.SplitOffsetHz, 0, 5000); _span.Value = Math.Clamp(s.SpanHz, 0, 192000);
        _maxCh.Value = Math.Clamp(s.MaxChannels, 1, 120); _linger.Value = Math.Clamp(s.LingerSec, 3, 600);
        _repeats.Value = Math.Clamp(s.CallRepeats, 1, 3); _rttyRev.Checked = s.RttyReverse;
        _spots.Checked = s.SendSpots; _spot5.Checked = s.Spot5nn; _life.Value = Math.Clamp(s.SpotLifetimeMin, 1, 120);
        _hold5.Value = Math.Clamp(s.FiveNnHoldSec, 3, 300); _beep.Checked = s.Beep5nn;
        _font.Value = (decimal)Math.Clamp(s.FontSize, 7f, 20f);
        SetColorButton(_cCw, s.ColorCw); SetColorButton(_cRy, s.ColorRtty); SetColorButton(_c5, s.Color5nn);
        _cCw.Click += (_, _) => s.ColorCw = PickColor(_cCw, s.ColorCw);
        _cRy.Click += (_, _) => s.ColorRtty = PickColor(_cRy, s.ColorRtty);
        _c5.Click += (_, _) => s.Color5nn = PickColor(_c5, s.Color5nn);

        ok.Click += (_, _) =>
        {
            s.Host = _host.Text.Trim().Length > 0 ? _host.Text.Trim() : "127.0.0.1";
            s.Port = (int)_port.Value; s.Receiver = (int)_rx.Value;
            s.IqSampleRate = int.Parse((string)_sr.SelectedItem!);
            s.SwapIq = _swap.Checked; s.AutoConnect = _auto.Checked;
            s.SplitOffsetHz = (int)_offset.Value; s.SpanHz = (int)_span.Value;
            s.MaxChannels = (int)_maxCh.Value; s.LingerSec = (int)_linger.Value;
            s.CallRepeats = (int)_repeats.Value; s.RttyReverse = _rttyRev.Checked;
            s.SendSpots = _spots.Checked; s.Spot5nn = _spot5.Checked; s.SpotLifetimeMin = (int)_life.Value;
            s.FiveNnHoldSec = (int)_hold5.Value; s.Beep5nn = _beep.Checked; s.FontSize = (float)_font.Value;
        };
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
