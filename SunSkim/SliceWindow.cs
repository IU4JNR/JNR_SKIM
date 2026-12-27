using System;
using System.Drawing;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>
/// Borderless, movable and resizable window with the text decoded on one slice. Drag it by its top strip, resize
/// it by its edges; right-click for colours, font and transparency. It has no owner, so it stays visible when the
/// main window is minimised.
/// </summary>
public sealed class SliceWindow : Form
{
    private const int HeaderH = 22, Edge = 6;
    public readonly SliceWinCfg Cfg;
    public event Action? Changed;                 // place, size or look changed: save the settings
    public event Action? HideAllRequested;

    private readonly TextBox _txt = new() { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.None, TabStop = false, WordWrap = true };
    private readonly CheckBox _pin = new() { Text = L.T("Sopra"), AutoSize = true, Font = new Font("Segoe UI", 7.5f), TabStop = false };
    private readonly Button _cfgBtn = new() { Text = "⚙", FlatStyle = FlatStyle.Flat, TabStop = false, Font = new Font("Segoe UI", 8f) };
    private readonly System.Windows.Forms.Timer _blinkTimer = new() { Interval = 300 };
    private string _title = "";
    private string _lastText = "";
    private bool _blinking, _phase, _allowClose;

    public SliceWindow(SliceWinCfg cfg)
    {
        Cfg = cfg;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        MinimumSize = new Size(150, 60);
        Size = new Size(Math.Max(150, cfg.W), Math.Max(60, cfg.H));
        _cfgBtn.FlatAppearance.BorderSize = 0;
        _txt.Cursor = Cursors.Default;
        Controls.Add(_txt);
        Controls.Add(_pin);
        Controls.Add(_cfgBtn);
        _pin.Checked = cfg.Topmost;
        _pin.CheckedChanged += (_, _) => { Cfg.Topmost = _pin.Checked; TopMost = _pin.Checked; Changed?.Invoke(); };
        _cfgBtn.Click += (_, _) => ShowConfig();
        var menu = new ContextMenuStrip();
        menu.Items.Add(L.T("Impostazioni finestra…"), null, (_, _) => ShowConfig());
        var top = new ToolStripMenuItem(L.T("Sempre in primo piano")) { CheckOnClick = true };
        top.Click += (_, _) => _pin.Checked = top.Checked;
        menu.Opening += (_, _) => top.Checked = _pin.Checked;
        menu.Items.Add(top);
        menu.Items.Add(L.T("Nascondi le finestre slice"), null, (_, _) => HideAllRequested?.Invoke());
        ContextMenuStrip = menu;
        _txt.ContextMenuStrip = menu;
        _blinkTimer.Tick += (_, _) => { if (_blinking) { _phase = !_phase; ApplyColors(); Invalidate(); } };
        _blinkTimer.Start();
        ResizeEnd += (_, _) => SavePlace();
        ApplyLook();
        TopMost = cfg.Topmost;
        LayoutChildren();
    }

    protected override bool ShowWithoutActivation => true;

    // ---------------------------------------------------------------- look

    public void ApplyLook()
    {
        double op = Math.Clamp(Cfg.OpacityPct, 20, 100) / 100.0;
        Opacity = op;
        try { _txt.Font = new Font(Cfg.FontName, Math.Clamp(Cfg.FontSize, 6f, 48f)); } catch { _txt.Font = new Font("Consolas", 11f); }
        ApplyColors();
        Invalidate();
    }

    private static Color Opaque(int argb) => Color.FromArgb(255, Color.FromArgb(argb));

    private void ApplyColors()
    {
        Color back = Opaque(Cfg.Back), fore = Opaque(Cfg.Fore);
        if (_blinking && _phase) { back = Color.Yellow; fore = Color.Black; }
        BackColor = back;
        _txt.BackColor = back; _txt.ForeColor = fore;
        _pin.BackColor = back; _pin.ForeColor = fore;
        _cfgBtn.BackColor = back; _cfgBtn.ForeColor = fore;
    }

    // ---------------------------------------------------------------- content

    public void SetView(SliceView v)
    {
        _title = $"{v.Name}  {v.FreqHz / 1000.0:0.00} kHz  {v.Wpm:0} WPM" + (v.Outside ? "  (" + L.T("fuori banda") + ")" : "");
        string t = v.Text.Replace("\r", "").Replace("\n", "\r\n");
        if (t != _lastText)
        {
            _lastText = t;
            _txt.Text = t;
            _txt.SelectionStart = t.Length;
            _txt.ScrollToCaret();
        }
        bool blink = Cfg.BlinkOn5nn && v.FiveNnAgo < 6.0;
        if (blink != _blinking) { _blinking = blink; _phase = false; ApplyColors(); }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Color fore = _blinking && _phase ? Color.Black : Opaque(Cfg.Fore);
        using (var hb = new SolidBrush(Color.FromArgb(60, fore)))
            g.FillRectangle(hb, 0, 0, Width, HeaderH);
        using (var f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
        using (var b = new SolidBrush(fore))
            g.DrawString(_title, f, b, 6, 3);
        using (var p = new Pen(_blinking ? Color.Yellow : Color.FromArgb(120, fore), _blinking ? 3f : 1f))
            g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutChildren(); Invalidate(); }

    private void LayoutChildren()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        _txt.SetBounds(Edge, HeaderH + 2, Math.Max(10, w - 2 * Edge), Math.Max(10, h - HeaderH - 2 - Edge));
        _cfgBtn.SetBounds(w - Edge - 22, 2, 22, 18);
        _pin.Location = new Point(_cfgBtn.Left - _pin.Width - 2, 3);
    }

    // ---------------------------------------------------------------- move and resize (no border)

    private const int WM_NCHITTEST = 0x84, HTCLIENT = 1, HTCAPTION = 2;
    private const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if ((int)m.Result == HTCLIENT)
            {
                long lp = m.LParam.ToInt64();
                var pt = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
                bool l = pt.X < Edge, r = pt.X >= Width - Edge, t = pt.Y < Edge, b = pt.Y >= Height - Edge;
                int code = HTCLIENT;
                if (t && l) code = HTTOPLEFT; else if (t && r) code = HTTOPRIGHT;
                else if (b && l) code = HTBOTTOMLEFT; else if (b && r) code = HTBOTTOMRIGHT;
                else if (l) code = HTLEFT; else if (r) code = HTRIGHT;
                else if (t) code = HTTOP; else if (b) code = HTBOTTOM;
                else if (pt.Y < HeaderH) code = HTCAPTION;
                m.Result = (IntPtr)code;
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void SavePlace()
    {
        Cfg.X = Left; Cfg.Y = Top; Cfg.W = Width; Cfg.H = Height;
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------- configuration dialog

    private void ShowConfig()
    {
        using var dlg = new Form
        {
            Text = L.T("Finestra slice") + " " + Cfg.Name, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(330, 232), TopMost = true
        };
        var bBack = new Button { Text = L.T("Colore sfondo…") };
        bBack.SetBounds(12, 12, 150, 28);
        var bFore = new Button { Text = L.T("Colore testo…") }; bFore.SetBounds(168, 12, 150, 28);
        var bFont = new Button { Text = L.T("Carattere…") }; bFont.SetBounds(12, 48, 306, 28);
        var lOp = new Label { Text = L.T("Trasparenza (opacità)"), AutoSize = true, Left = 12, Top = 90 };
        var tr = new TrackBar { Minimum = 20, Maximum = 100, TickFrequency = 10, Value = Math.Clamp(Cfg.OpacityPct, 20, 100), Left = 8, Top = 108, Width = 314 };
        var cBlink = new CheckBox { Text = L.T("Lampeggia quando legge 5NN"), AutoSize = true, Left = 12, Top = 154, Checked = Cfg.BlinkOn5nn };
        var cTop = new CheckBox { Text = L.T("Sempre in primo piano"), AutoSize = true, Left = 12, Top = 178, Checked = Cfg.Topmost };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK }; ok.SetBounds(238, 194, 80, 28);
        dlg.Controls.AddRange(new Control[] { bBack, bFore, bFont, lOp, tr, cBlink, cTop, ok });
        dlg.AcceptButton = ok;
        bBack.Click += (_, _) =>
        {
            using var cd = new ColorDialog { Color = Opaque(Cfg.Back), FullOpen = true };
            if (cd.ShowDialog(dlg) == DialogResult.OK) { Cfg.Back = cd.Color.ToArgb(); ApplyLook(); }
        };
        bFore.Click += (_, _) =>
        {
            using var cd = new ColorDialog { Color = Opaque(Cfg.Fore), FullOpen = true };
            if (cd.ShowDialog(dlg) == DialogResult.OK) { Cfg.Fore = cd.Color.ToArgb(); ApplyLook(); }
        };
        bFont.Click += (_, _) =>
        {
            using var fd = new FontDialog { Font = _txt.Font, FontMustExist = true, ShowColor = false };
            if (fd.ShowDialog(dlg) == DialogResult.OK) { Cfg.FontName = fd.Font.FontFamily.Name; Cfg.FontSize = fd.Font.Size; ApplyLook(); }
        };
        tr.ValueChanged += (_, _) => { Cfg.OpacityPct = tr.Value; ApplyLook(); };
        cBlink.CheckedChanged += (_, _) => Cfg.BlinkOn5nn = cBlink.Checked;
        cTop.CheckedChanged += (_, _) => _pin.Checked = cTop.Checked;
        dlg.ShowDialog(this);
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------- closing

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        base.OnFormClosing(e);
    }

    public void ForceClose() { _allowClose = true; _blinkTimer.Stop(); Close(); }
}
