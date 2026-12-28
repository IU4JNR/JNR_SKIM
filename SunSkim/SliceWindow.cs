using System;
using System.Drawing;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>
/// Borderless, movable and resizable window with the text decoded on one slice: no frame, no buttons. Drag it
/// anywhere to move it, drag its edges to resize it, right-click for the settings. It has no owner, so it stays
/// visible when the main window is minimised.
/// </summary>
public sealed class SliceWindow : Form
{
    private const int Edge = 6;
    public readonly SliceWinCfg Cfg;
    public event Action? Changed;                 // place, size or look changed: save the settings
    public event Action? HideAllRequested;
    /// <summary>Optional extra check that a call-like word is a real callsign (valid prefix).</summary>
    public Func<string, bool>? CallCheck;

    private static readonly System.Text.RegularExpressions.Regex CallRx = new(
        @"^(?:[A-Z0-9]{1,3}/)?(?:[A-Z]{1,2}|[0-9][A-Z]{1,2}|[A-Z][0-9])[0-9][A-Z]{1,4}(?:/[A-Z0-9]{1,4})?$",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly System.Windows.Forms.Timer _blinkTimer = new() { Interval = 300 };
    private Font _font = new("Consolas", 11f);
    private Font _titleFont = new("Segoe UI", 8f);
    private Font _hotFont = new("Segoe UI", 10f, FontStyle.Bold);
    private string _titleA = "", _titleB = "", _hot = "";
    private string _title = "";
    private string _text = "";
    private bool _blinking, _phase, _allowClose;

    public SliceWindow(SliceWinCfg cfg)
    {
        Cfg = cfg;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        MinimumSize = new Size(120, 50);
        Size = new Size(Math.Max(120, cfg.W), Math.Max(50, cfg.H));
        _blinkTimer.Tick += (_, _) => { if (_blinking) { _phase = !_phase; Invalidate(); } };
        _blinkTimer.Start();
        ResizeEnd += (_, _) => SavePlace();
        ApplyLook();
        TopMost = cfg.Topmost;
    }

    protected override bool ShowWithoutActivation => true;

    // ---------------------------------------------------------------- look

    public void ApplyLook()
    {
        Opacity = Math.Clamp(Cfg.OpacityPct, 20, 100) / 100.0;
        try { _font = new Font(Cfg.FontName, Math.Clamp(Cfg.FontSize, 6f, 48f)); } catch { _font = new Font("Consolas", 11f); }
        try { _hotFont = new Font(Cfg.HotFontName, Math.Clamp(Cfg.HotFontSize, 6f, 48f), FontStyle.Bold); } catch { _hotFont = new Font("Segoe UI", 10f, FontStyle.Bold); }
        BackColor = Opaque(Cfg.Back);
        Invalidate();
    }

    private static Color Opaque(int argb) => Color.FromArgb(255, Color.FromArgb(argb));

    // ---------------------------------------------------------------- content

    public void SetView(SliceView v)
    {
        string titleA = $"{v.Name}  {v.TargetHz / 1000.0:0.00} kHz";
        string titleB = $"{v.Wpm:0} WPM" + (v.Outside ? "  (" + L.T("fuori banda") + ")" : "");
        string title = titleA + "|" + _hot + "|" + titleB;
        bool blink = Cfg.BlinkOn5nn && v.FiveNnAgo < 6.0;
        string text = v.Text.Replace("\r", "");
        bool changed = title != _title || text != _text || blink != _blinking;
        _title = title; _text = text; _titleA = titleA; _titleB = titleB;
        string hot = FindHot(text);
        if (hot != _hot) { _hot = hot; changed = true; }
        if (blink != _blinking) { _blinking = blink; _phase = false; }
        if (changed) Invalidate();
    }

    /// <summary>The callsign decoded more than once in the window (the most recent one), or "" if none.</summary>
    private string FindHot(string text)
    {
        var count = new System.Collections.Generic.Dictionary<string, int>();
        string best = "";
        foreach (string raw in text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string w = raw.Trim('?', ',', '.', '!', '=', '+');
            if (!IsCall(w)) continue;
            count[w] = count.TryGetValue(w, out int c) ? c + 1 : 1;
            if (count[w] >= 2) best = w;                    // last call to reach two or more
        }
        return best;
    }

    private bool IsCall(string w)
    {
        w = w.Trim('?', ',', '.', '!', '=', '+');
        return w.Length >= 3 && CallRx.IsMatch(w) && (CallCheck?.Invoke(w) ?? true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color back = _blinking && _phase ? Color.Yellow : Opaque(Cfg.Back);
        Color fore = _blinking && _phase ? Color.Black : Opaque(Cfg.Fore);
        Color callCol = _blinking && _phase ? Color.DarkRed : Opaque(Cfg.CallColor);
        g.Clear(back);
        var fl = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
        Color dimCol = _blinking && _phase ? Color.Black : Opaque(Cfg.TitleColor);
        var big = new Size(int.MaxValue, int.MaxValue);
        int tx = Edge, tw;
        int titleH = _titleFont.Height;
        if (_hot.Length > 0) titleH = Math.Max(titleH, _hotFont.Height);
        int ty = 2 + (titleH - _titleFont.Height) / 2;
        TextRenderer.DrawText(g, _titleA, _titleFont, new Point(tx, ty), dimCol, fl);
        tx += TextRenderer.MeasureText(g, _titleA, _titleFont, big, fl).Width + 8;
        if (_hot.Length > 0)
        {
            TextRenderer.DrawText(g, _hot, _hotFont, new Point(tx, 2 + (titleH - _hotFont.Height) / 2), Cfg.ColorCalls ? callCol : fore, fl);
            tw = TextRenderer.MeasureText(g, _hot, _hotFont, big, fl).Width; tx += tw + 8;
        }
        TextRenderer.DrawText(g, _titleB, _titleFont, new Point(tx, ty), dimCol, fl);

        int top = Math.Max(_titleFont.Height, _hot.Length > 0 ? _hotFont.Height : 0) + 4, left = Edge, right = Width - Edge, bottom = Height - 3;
        if (right - left < 20 || bottom - top < _font.Height) return;
        int lineH = _font.Height;
        int spaceW = TextRenderer.MeasureText(g, "A A", _font, new Size(int.MaxValue, int.MaxValue), fl).Width
                   - 2 * TextRenderer.MeasureText(g, "A", _font, new Size(int.MaxValue, int.MaxValue), fl).Width;
        if (spaceW < 2) spaceW = _font.Height / 2;

        // lay the words out in lines, then draw the last lines that fit
        var lines = new System.Collections.Generic.List<System.Collections.Generic.List<(string W, int X, bool Call)>> { new() };
        int x = left;
        foreach (string para in _text.Split('\n'))
        {
            if (lines[^1].Count > 0 || x != left) { lines.Add(new()); x = left; }
            foreach (string w in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int ww = TextRenderer.MeasureText(g, w, _font, new Size(int.MaxValue, int.MaxValue), fl).Width;
                if (x > left && x + ww > right) { lines.Add(new()); x = left; }
                lines[^1].Add((w, x, Cfg.ColorCalls && IsCall(w)));
                x += ww + spaceW;
            }
        }
        int fit = Math.Max(1, (bottom - top) / lineH);
        int first = Math.Max(0, lines.Count - fit);
        int y = top;
        for (int i = first; i < lines.Count; i++, y += lineH)
            foreach (var (w, wx, call) in lines[i])
                TextRenderer.DrawText(g, w, _font, new Point(wx, y), call ? callCol : fore, fl);
    }

    // ---------------------------------------------------------------- move and resize (no border)

    private const int WM_NCHITTEST = 0x84, WM_NCRBUTTONDOWN = 0xA4, WM_NCRBUTTONUP = 0xA5, WM_CONTEXTMENU = 0x7B;
    private const int HTCLIENT = 1, HTCAPTION = 2;
    private const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            long lp = m.LParam.ToInt64();
            var pt = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
            bool l = pt.X < Edge, r = pt.X >= Width - Edge, t = pt.Y < Edge, b = pt.Y >= Height - Edge;
            int code = HTCAPTION;                               // anywhere else: drag to move
            if (t && l) code = HTTOPLEFT; else if (t && r) code = HTTOPRIGHT;
            else if (b && l) code = HTBOTTOMLEFT; else if (b && r) code = HTBOTTOMRIGHT;
            else if (l) code = HTLEFT; else if (r) code = HTRIGHT;
            else if (t) code = HTTOP; else if (b) code = HTBOTTOM;
            m.Result = (IntPtr)code;
            return;
        }
        if (m.Msg == WM_NCRBUTTONUP) { BeginInvoke(new Action(ShowConfig)); return; }      // right-click: settings
        if (m.Msg == WM_NCRBUTTONDOWN || m.Msg == WM_CONTEXTMENU) return;                  // no system menu
        base.WndProc(ref m);
    }

    private void SavePlace()
    {
        Cfg.X = Left; Cfg.Y = Top; Cfg.W = Width; Cfg.H = Height;
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------- configuration dialog (right-click)

    private void ShowConfig()
    {
        using var dlg = new Form
        {
            Text = L.T("Finestra slice") + " " + Cfg.Name, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(330, 372), TopMost = true
        };
        var bBack = new Button { Text = L.T("Colore sfondo…") }; bBack.SetBounds(12, 12, 150, 28);
        var bFore = new Button { Text = L.T("Colore testo…") }; bFore.SetBounds(168, 12, 150, 28);
        var bFont = new Button { Text = L.T("Carattere testo…") }; bFont.SetBounds(12, 48, 150, 28);
        var bHot = new Button { Text = L.T("Carattere nominativo (titolo)…") }; bHot.SetBounds(168, 48, 150, 28);
        var cCall = new CheckBox { Text = L.T("Colora i nominativi"), AutoSize = true, Left = 12, Top = 88, Checked = Cfg.ColorCalls };
        var bTitle = new Button { Text = L.T("Colore titolo (frequenza, WPM)…") }; bTitle.SetBounds(12, 118, 306, 28);
        var bCall = new Button { Text = L.T("Colore nominativi…") }; bCall.SetBounds(168, 82, 150, 28);
        var lOp = new Label { Text = L.T("Trasparenza (opacità)"), AutoSize = true, Left = 12, Top = 196 };
        var tr = new TrackBar { Minimum = 20, Maximum = 100, TickFrequency = 10, Value = Math.Clamp(Cfg.OpacityPct, 20, 100), Left = 8, Top = 214, Width = 314 };
        var cBlink = new CheckBox { Text = L.T("Lampeggia quando legge 5NN"), AutoSize = true, Left = 12, Top = 260, Checked = Cfg.BlinkOn5nn };
        var cTop = new CheckBox { Text = L.T("Sempre in primo piano"), AutoSize = true, Left = 12, Top = 284, Checked = Cfg.Topmost };
        var bHide = new Button { Text = L.T("Nascondi le finestre slice") }; bHide.SetBounds(12, 328, 190, 28);
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK }; ok.SetBounds(238, 328, 80, 28);
        dlg.Controls.AddRange(new Control[] { bBack, bFore, bFont, bHot, bTitle, cCall, bCall, lOp, tr, cBlink, cTop, bHide, ok });
        dlg.AcceptButton = ok;
        void Pick(Func<int> get, Action<int> set)
        {
            using var cd = new ColorDialog { Color = Opaque(get()), FullOpen = true };
            if (cd.ShowDialog(dlg) == DialogResult.OK) { set(cd.Color.ToArgb()); ApplyLook(); }
        }
        bBack.Click += (_, _) => Pick(() => Cfg.Back, v => Cfg.Back = v);
        bFore.Click += (_, _) => Pick(() => Cfg.Fore, v => Cfg.Fore = v);
        bTitle.Click += (_, _) => Pick(() => Cfg.TitleColor, v => Cfg.TitleColor = v);
        bCall.Click += (_, _) => Pick(() => Cfg.CallColor, v => { Cfg.CallColor = v; Cfg.ColorCalls = true; cCall.Checked = true; });
        bFont.Click += (_, _) =>
        {
            using var fd = new FontDialog { Font = _font, FontMustExist = true, ShowColor = false };
            if (fd.ShowDialog(dlg) == DialogResult.OK) { Cfg.FontName = fd.Font.FontFamily.Name; Cfg.FontSize = fd.Font.Size; ApplyLook(); }
        };
        bHot.Click += (_, _) =>
        {
            using var fd = new FontDialog { Font = _hotFont, FontMustExist = true, ShowColor = false };
            if (fd.ShowDialog(dlg) == DialogResult.OK) { Cfg.HotFontName = fd.Font.FontFamily.Name; Cfg.HotFontSize = fd.Font.Size; ApplyLook(); }
        };
        cCall.CheckedChanged += (_, _) => { Cfg.ColorCalls = cCall.Checked; Invalidate(); };
        tr.ValueChanged += (_, _) => { Cfg.OpacityPct = tr.Value; ApplyLook(); };
        cBlink.CheckedChanged += (_, _) => Cfg.BlinkOn5nn = cBlink.Checked;
        cTop.CheckedChanged += (_, _) => { Cfg.Topmost = cTop.Checked; TopMost = cTop.Checked; };
        bHide.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; HideAllRequested?.Invoke(); };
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
