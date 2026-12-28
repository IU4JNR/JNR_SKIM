using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>
/// Horizontal display: frequency runs left (low) to right (high). Frequency scale on top, a falling
/// waterfall (newest line at the top) in the middle, decoded callsigns underneath on 1–12 rows (drag the divider).
/// </summary>
public sealed class WaterfallPanel : Control
{
    public double Lo { get; set; } = 14_025_500;
    public double Hi { get; set; } = 14_027_500;
    /// <summary>Decode window; when the view is centred elsewhere the area outside it is dimmed.</summary>
    public double DecodeLo { get; set; }
    /// <summary>Split: callsign of the DX station on VFO A (decoded, or from the cluster).</summary>
    public string? DxCall { get; set; }
    public bool DxFromCluster { get; set; }
    public double DecodeHi { get; set; }
    public double VfoA { get; set; }
    public double VfoB { get; set; }
    public bool Split { get; set; }
    /// <summary>The last three 5NN (frequency, rank 0 = newest red / 1 yellow / 2 oldest green) and their symbol.</summary>
    public System.Collections.Generic.IReadOnlyList<(double F, int Rank)> FiveNnMarks { get; set; } = Array.Empty<(double, int)>();
    public string FiveNnSymbol { get; set; } = "\u25BC";
    /// <summary>Trend Bar: -1 / +1 = the DX answers left / right of VFO B, 0 = off.</summary>
    public int TrendDir { get; set; }
    public int FiveNnFontSize { get; set; } = 14;
    public int TrendFontSize { get; set; } = 14;
    private Font? _fiveFont, _trendFont;
    private int _fiveFontPt, _trendFontPt;
    private Font SymFont(ref Font? cache, ref int pt, int want)
    {
        want = Math.Clamp(want, 6, 60);
        if (cache == null || pt != want) { cache?.Dispose(); cache = new Font("Segoe UI Symbol", want, FontStyle.Bold); pt = want; }
        return cache!;
    }
    public Color TrendColor { get; set; } = Color.Red;
    public string TrendLeft { get; set; } = "\u25C4";
    public string TrendRight { get; set; } = "\u25BA";
    public IReadOnlyList<ChannelView> Channels { get; set; } = Array.Empty<ChannelView>();
    public Color CwColor { get; set; } = Color.FromArgb(64, 224, 112);
    public Color RttyColor { get; set; } = Color.FromArgb(64, 200, 255);
    public Color FiveNnColor { get; set; } = Color.FromArgb(255, 48, 48);
    public double FiveNnHoldSec { get; set; } = 20;
    public string Message { get; set; } = "";
    public string Status { get; set; } = "";
    public string Alert { get; set; } = "";
    public bool AlertIs5nn { get; set; }
    public int MaxRows { get; set; } = 3;

    public event Action<ChannelView>? ChannelClicked;
    public event Action<double>? FrequencyClicked;
    public event Action<int>? WheelSteps;
    public event Action<int>? ScaleSteps;
    public event Action? MenuHandleClicked;
    /// <summary>Draw the "▾ menu" tab (only for the old auto-hiding toolbar).</summary>
    public bool ShowMenuHandle { get; set; } = true;
    /// <summary>The divider between waterfall and callsigns was dragged: new number of rows.</summary>
    public event Action<int>? RowsChanged;
    /// <summary>TEST mode: labels silent this long get a white border (0 = off).</summary>
    public double SilentBorderSec { get; set; }
    private bool _dragDivider;
    private readonly Dictionary<int, (int Row, DateTime Seen)> _rowOf = new();   // row kept per station
    private bool _dragged;

    private Bitmap? _wf;
    private int[] _pix = Array.Empty<int>();
    private int _wfW, _wfH;
    private double _wfLo, _wfHi;
    private readonly int[] _palette = BuildPalette();
    private readonly List<(Rectangle r, ChannelView v)> _hits = new();
    private Rectangle _menuHandle;
    /// <summary>Optional callsign → country name, shown in the tooltip.</summary>
    public Func<string, string?>? CountryOf { get; set; }
    /// <summary>Small coloured indicators drawn after the status line (cluster link, country filter).</summary>
    public (string Text, Color Color)[] Badges { get; set; } = Array.Empty<(string, Color)>();
    private readonly ToolTip _tip = new() { InitialDelay = 400, ReshowDelay = 100, AutoPopDelay = 15000 };
    private int _tipId = -1;

    public WaterfallPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(8, 10, 18);
        ForeColor = Color.Gainsboro;
    }

    // ---------------- geometry ----------------

    private int ScaleH => Font.Height + 8;
    private int RowH => Font.Height + 10;
    private int Rows
    {
        get
        {
            // keep at least 40 px of waterfall; fewer label rows on a very low window
            int rows = Math.Clamp(MaxRows, 1, 12);
            while (rows > 1 && Height - ScaleH - rows * RowH - 8 < 40) rows--;
            return rows;
        }
    }
    private int LabelsH => Rows * RowH + 8;
    private int WfTop => ScaleH;
    private int WfH => Math.Max(10, Height - ScaleH - LabelsH);

    private float XOf(double f) => Hi <= Lo ? 0 : (float)((f - Lo) / (Hi - Lo) * (Width - 1));
    private double FOf(float x) => Lo + (Hi - Lo) * x / Math.Max(1, Width - 1);

    // ---------------- waterfall ----------------

    public void AddSpectrum(SpectrumFrame fr)
    {
        int w = Width, h = WfH;
        if (w < 2 || h < 2) return;
        if (_wf != null && _wfW == w && _wfH == h && _pix != null && (_wfLo != Lo || _wfHi != Hi) &&
            Math.Abs((_wfHi - _wfLo) - (Hi - Lo)) < 1e-6)
        {
            // same width, only moved: slide the history sideways instead of clearing it
            int dx = (int)Math.Round((Lo - _wfLo) / ((Hi - Lo) / w));
            if (Math.Abs(dx) < w)
            {
                for (int y = 0; y < h; y++)
                {
                    int row = y * w;
                    if (dx > 0) { Array.Copy(_pix, row + dx, _pix, row, w - dx); Array.Clear(_pix, row + w - dx, dx); }
                    else if (dx < 0) { Array.Copy(_pix, row, _pix, row - dx, w + dx); Array.Clear(_pix, row, -dx); }
                }
                _wfLo = Lo; _wfHi = Hi;
            }
        }
        if (_wf == null || _wfW != w || _wfH != h || _wfLo != Lo || _wfHi != Hi)
        {
            _wf?.Dispose();
            _wf = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            _pix = new int[w * h];
            _wfW = w; _wfH = h; _wfLo = Lo; _wfHi = Hi;
        }
        // fall: everything moves down one line, the new spectrum is the top line
        Array.Copy(_pix, 0, _pix, w, w * (h - 1));
        int n = fr.Db.Length;
        double f0 = fr.CenterHz - fr.BinHz * (n / 2);
        double hzPerPx = (Hi - Lo) / w;
        for (int x = 0; x < w; x++)
        {
            double fl = Lo + x * hzPerPx, fh = fl + hzPerPx;
            int b0 = (int)Math.Floor((fl - f0) / fr.BinHz), b1 = (int)Math.Ceiling((fh - f0) / fr.BinHz);
            float v = -999;
            if (b1 >= 0 && b0 < n)
            {
                b0 = Math.Max(0, b0); b1 = Math.Min(n - 1, Math.Max(b0, b1));
                for (int b = b0; b <= b1; b++) v = Math.Max(v, fr.Db[b]);
            }
            double rel = v <= -998 ? 0 : (v - fr.NoiseDb + 3) / 33.0;
            if (!double.IsFinite(rel)) rel = 0;
            _pix[x] = _palette[(int)Math.Clamp(rel * 255, 0, 255)];
        }
        var data = _wf.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            if (data.Stride == w * 4) Marshal.Copy(_pix, 0, data.Scan0, w * h);
            else for (int y = 0; y < h; y++) Marshal.Copy(_pix, y * w, data.Scan0 + y * data.Stride, w);
        }
        finally { _wf.UnlockBits(data); }
    }

    private static int[] BuildPalette()
    {
        var stops = new (double t, Color c)[]
        {
            (0.00, Color.FromArgb(0, 0, 0)), (0.20, Color.FromArgb(0, 0, 110)), (0.40, Color.FromArgb(0, 140, 200)),
            (0.60, Color.FromArgb(40, 220, 60)), (0.78, Color.FromArgb(255, 230, 0)), (0.90, Color.FromArgb(255, 60, 0)),
            (1.00, Color.FromArgb(255, 255, 255)),
        };
        var pal = new int[256];
        for (int i = 0; i < 256; i++)
        {
            double t = i / 255.0;
            int k = 0;
            while (k < stops.Length - 2 && t > stops[k + 1].t) k++;
            var (t0, c0) = stops[k]; var (t1, c1) = stops[k + 1];
            double a = Math.Clamp((t - t0) / (t1 - t0), 0, 1);
            int r = (int)(c0.R + (c1.R - c0.R) * a), g = (int)(c0.G + (c1.G - c0.G) * a), b = (int)(c0.B + (c1.B - c0.B) * a);
            pal[i] = (r << 16) | (g << 8) | b;
        }
        return pal;
    }

    // ---------------- painting ----------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int w = Width, h = Height;
        if (w < 20 || h < 20 || Hi <= Lo) return;
        int wfTop = WfTop, wfH = WfH, labTop = wfTop + wfH;

        using var font = new Font(Font.FontFamily, Font.Size, FontStyle.Regular);
        using var small = new Font(Font.FontFamily, Math.Max(6.5f, Font.Size - 1.5f), FontStyle.Regular);
        using var bold = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);

        // waterfall
        if (_wf != null && _wfW == w && _wfH == wfH) g.DrawImageUnscaled(_wf, 0, wfTop);
        else g.FillRectangle(Brushes.Black, 0, wfTop, w, wfH);

        // view centred away from the decode window: dim what is not decoded
        if (DecodeHi > DecodeLo && (DecodeLo > Lo + 1 || DecodeHi < Hi - 1))
        {
            using var dim = new SolidBrush(Color.FromArgb(120, 0, 0, 0));
            using var edge = new Pen(Color.FromArgb(150, 0, 200, 255));
            float xl = XOf(DecodeLo), xr = XOf(DecodeHi);
            if (xl > 0) { g.FillRectangle(dim, 0, wfTop, Math.Min(xl, w), wfH); if (xl < w) g.DrawLine(edge, xl, wfTop, xl, labTop); }
            if (xr < w) { g.FillRectangle(dim, Math.Max(0, xr), wfTop, w - Math.Max(0, xr), wfH); if (xr > 0) g.DrawLine(edge, xr, wfTop, xr, labTop); }
        }

        // frequency scale (top strip)
        using (var sb = new SolidBrush(Color.FromArgb(20, 24, 34))) g.FillRectangle(sb, 0, 0, w, wfTop);
        double span = Hi - Lo;
        double[] steps = { 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000, 10000, 20000 };
        double minPx = TextRenderer.MeasureText("14025.00", small).Width + 24;
        double step = steps.FirstOrDefault(s => s / span * w >= minPx);
        if (step == 0) step = 20000;
        using var tickPen = new Pen(Color.FromArgb(110, 120, 140));
        using var gridPen = new Pen(Color.FromArgb(26, 255, 255, 255));
        for (double f = Math.Ceiling(Lo / step) * step; f <= Hi; f += step)
        {
            float x = XOf(f);
            g.DrawLine(tickPen, x, wfTop - 6, x, wfTop);
            g.DrawLine(gridPen, x, wfTop, x, labTop);
            string txt = (f / 1000.0).ToString(step >= 1000 ? "F0" : step >= 100 ? "F1" : "F2", CultureInfo.InvariantCulture);
            var sz = TextRenderer.MeasureText(txt, small);
            TextRenderer.DrawText(g, txt, small, new Point((int)x - sz.Width / 2, 2), Color.FromArgb(170, 180, 200));
        }

        // VFO markers
        void Marker(double f, Color c, string tag)
        {
            if (f < Lo || f > Hi || f <= 0) return;
            float x = XOf(f);
            using var p = new Pen(c, 2) { DashStyle = DashStyle.Dash };
            g.DrawLine(p, x, wfTop, x, labTop);
            TextRenderer.DrawText(g, tag, small, new Point((int)x + 3, wfTop + 2), c);
        }
        if (!Split) Marker(VfoA, Color.Gold, "A");
        else
        {
            // split (5NN function on): the DX station line is yellow, its call red on white; the TX line (VFO B) is red
            if (VfoA >= Lo && VfoA <= Hi && VfoA > 0)
            {
                float xa = XOf(VfoA);
                using var pa = new Pen(Color.Yellow, 2);
                g.DrawLine(pa, xa, wfTop, xa, labTop);
                string dx = DxCall != null ? DxCall + (DxFromCluster ? " (cluster)" : "") : "DX";
                var dsz = TextRenderer.MeasureText(dx, bold);
                int dxl = (int)Math.Min(Math.Max(0, xa - dsz.Width / 2f), w - dsz.Width - 2);
                var box = new Rectangle(dxl, wfTop + 22, dsz.Width + 2, dsz.Height);
                if (DxCall != null)
                {
                    g.FillRectangle(Brushes.White, box);
                    g.DrawRectangle(Pens.Red, box);
                    TextRenderer.DrawText(g, dx, bold, new Point(box.Left + 1, box.Top), Color.Red);
                }
                else TextRenderer.DrawText(g, dx, bold, new Point(box.Left + 1, box.Top), Color.Yellow);
            }
            if (VfoB >= Lo && VfoB <= Hi && VfoB > 0)
            {
                float xb = XOf(VfoB);
                using var pb = new Pen(Color.Red, 2);
                g.DrawLine(pb, xb, wfTop, xb, labTop);
                TextRenderer.DrawText(g, "TX", small, new Point((int)xb + 3, wfTop + 2), Color.Red);
            }
        }

        // the last three 5NN: newest red, then yellow, oldest green
        foreach (var (mf, rank) in FiveNnMarks)
        {
            if (mf < Lo || mf > Hi) continue;
            var col = rank == 0 ? Color.FromArgb(255, 40, 40) : rank == 1 ? Color.FromArgb(255, 230, 0) : Color.FromArgb(50, 205, 50);
            string sym = string.IsNullOrWhiteSpace(FiveNnSymbol) ? "\u25BC" : FiveNnSymbol;
            var sf = SymFont(ref _fiveFont, ref _fiveFontPt, FiveNnFontSize);
            var ssz = TextRenderer.MeasureText(sym, sf);
            int sx = (int)Math.Min(Math.Max(0, XOf(mf) - ssz.Width / 2f), w - ssz.Width - 2);
            TextRenderer.DrawText(g, sym, sf, new Point(sx, wfTop + 2), col);
        }
        // Trend Bar: red arrow beside the TX line (VFO B)
        if (TrendDir != 0 && VfoB >= Lo && VfoB <= Hi && VfoB > 0)
        {
            string arrow = TrendDir < 0 ? TrendLeft : TrendRight;
            var tf = SymFont(ref _trendFont, ref _trendFontPt, TrendFontSize);
            var asz = TextRenderer.MeasureText(arrow, tf);
            float axb = XOf(VfoB);
            int ax = TrendDir < 0 ? (int)axb - asz.Width - 4 : (int)axb + 4;
            TextRenderer.DrawText(g, arrow, tf, new Point(Math.Max(0, ax), wfTop + 22), TrendColor);
        }

        // status (top-left over the waterfall) and alert (top-right)
        if (Status.Length > 0)
        {
            var sz = TextRenderer.MeasureText(Status, small);
            using var sbg = new SolidBrush(Color.FromArgb(170, 8, 10, 18));
            g.FillRectangle(sbg, 4, wfTop + 4, sz.Width + 8, sz.Height + 4);
            TextRenderer.DrawText(g, Status, small, new Point(8, wfTop + 6), Color.FromArgb(200, 210, 230));
        }
        {
            int bx = Status.Length > 0 ? 4 + TextRenderer.MeasureText(Status, small).Width + 14 : 4;
            foreach (var (text, col) in Badges)
            {
                if (text.Length == 0) continue;
                var bsz = TextRenderer.MeasureText(text, small);
                using var bb = new SolidBrush(Color.FromArgb(200, 8, 10, 18));
                using var bp = new Pen(col);
                g.FillRectangle(bb, bx, wfTop + 4, bsz.Width + 6, bsz.Height + 4);
                g.DrawRectangle(bp, bx, wfTop + 4, bsz.Width + 6, bsz.Height + 4);
                TextRenderer.DrawText(g, text, small, new Point(bx + 3, wfTop + 6), col);
                bx += bsz.Width + 12;
            }
        }
        bool blink = (Environment.TickCount / 350) % 2 == 0;
        if (Alert.Length > 0)
        {
            var sz = TextRenderer.MeasureText(Alert, bold);
            var r = new Rectangle(w - sz.Width - 24, wfTop + 4, sz.Width + 16, sz.Height + 6);
            using var abg = new SolidBrush(AlertIs5nn ? (blink ? FiveNnColor : Color.FromArgb(110, 20, 20)) : Color.FromArgb(200, 30, 50, 90));
            g.FillRectangle(abg, r);
            TextRenderer.DrawText(g, Alert, bold, new Point(r.Left + 8, r.Top + 3), Color.White);
        }

        // menu handle (top centre of the scale strip)
        if (ShowMenuHandle)
        {
            string mh = "▾ menu";
            var msz = TextRenderer.MeasureText(mh, small);
            _menuHandle = new Rectangle(w / 2 - msz.Width / 2 - 8, 0, msz.Width + 16, wfTop - 2);
            using (var mb = new SolidBrush(Color.FromArgb(40, 46, 62))) g.FillRectangle(mb, _menuHandle);
            TextRenderer.DrawText(g, mh, small, new Point(_menuHandle.Left + 8, 2), Color.FromArgb(190, 200, 220));
        }
        else _menuHandle = Rectangle.Empty;

        // labels area
        using (var lb = new SolidBrush(Color.FromArgb(14, 16, 24))) g.FillRectangle(lb, 0, labTop, w, h - labTop);
        _hits.Clear();
        double hold = FiveNnHoldSec;
        var items = Channels.Where(c => c.Visible && c.FreqHz >= Lo && c.FreqHz <= Hi).ToList();
        var texts = new string[items.Count];
        var widths = new float[items.Count];
        var layoutItems = new List<LabelLayout.Item>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var c = items[i];
            bool five = c.FiveNnAgo < hold;
            string main = c.Callsign ?? (five ? "5NN" : c.Candidate ?? Tail(SunSkim.Dsp.TextCleaner.Clean(c.Text, null, " "), 9));
            string tag = c.Mode == SigMode.Cw ? $"{c.Wpm:0}" : "RY";
            texts[i] = main + "|" + tag;
            float tw = TextRenderer.MeasureText(main, bold, Size.Empty, TextFormatFlags.NoPadding).Width
                     + TextRenderer.MeasureText(tag, small, Size.Empty, TextFormatFlags.NoPadding).Width + 22;
            widths[i] = tw;
            double prio = (five ? 1000 : 0) + (c.Callsign != null ? 100 : 0) + c.SnrDb;
            layoutItems.Add(new LabelLayout.Item(XOf(c.FreqHz), tw, prio));
        }
        // each label keeps the row it had, as long as it still fits there; none is hidden for lack of room
        var pref = items.Select(c => _rowOf.TryGetValue(c.Id, out var r) ? r.Row : -1).ToList();
        var places = LabelLayout.Assign(layoutItems, w, Rows, preferred: pref, neverHide: true);
        var now = DateTime.UtcNow;
        for (int i = 0; i < items.Count; i++) _rowOf[items[i].Id] = (places[i].Row, now);
        // a label out of view for a while (zoom, filter) still gets its row back when it returns
        foreach (var id in _rowOf.Where(kv => (now - kv.Value.Seen).TotalSeconds > 120).Select(kv => kv.Key).ToList()) _rowOf.Remove(id);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < items.Count; i++)
        {
            var pl = places[i];
            var c = items[i];
            bool five = c.FiveNnAgo < hold;
            bool stale = c.LastCharAgo > 15;
            bool silent = SilentBorderSec > 0 && c.LastCharAgo >= SilentBorderSec;   // TEST: about to be deleted
            Color mc = c.Mode == SigMode.Cw ? CwColor : RttyColor;
            if (stale) mc = Blend(mc, Color.Gray, 0.6);
            float fx = XOf(c.FreqHz);
            // tick on the waterfall's lower edge
            using (var tp = new Pen(five ? FiveNnColor : mc, 2)) g.DrawLine(tp, fx, labTop - 8, fx, labTop);
            if (pl.Row < 0) continue;
            var rect = new Rectangle((int)pl.Left, labTop + 4 + pl.Row * RowH, (int)widths[i], RowH - 4);
            using (var lp = new Pen(Color.FromArgb(170, five ? FiveNnColor : mc), five ? 2f : 1f))
                g.DrawLine(lp, fx, labTop, rect.Left + rect.Width / 2f, rect.Top);
            Color bg = five ? (blink ? FiveNnColor : Blend(FiveNnColor, Color.Black, 0.55))
                            : Blend(mc, Color.FromArgb(14, 16, 22), 0.8);
            // a callsign read but not confirmed yet: blinking box; confirmed: steady box
            bool unconfirmed = c.Callsign == null && c.Candidate != null && !five;
            Color border = silent ? Color.White : five ? Color.Yellow : unconfirmed ? (blink ? Color.Yellow : bg) : mc;
            using (var path = Rounded(rect, 5))
            using (var bb = new SolidBrush(bg))
            using (var bp = new Pen(border, silent || five || unconfirmed ? 2f : 1f))
            {
                g.FillPath(bb, path);
                g.DrawPath(bp, path);
            }
            var parts = texts[i].Split('|');
            int tx = rect.Left + 8, ty = rect.Top + (rect.Height - bold.Height) / 2;
            Color fg = five ? Color.Yellow : (c.Callsign != null ? Color.White : unconfirmed ? Blend(Color.White, mc, 0.35) : mc);
            TextRenderer.DrawText(g, parts[0], bold, new Point(tx, ty), fg);
            tx += TextRenderer.MeasureText(parts[0], bold, Size.Empty, TextFormatFlags.NoPadding).Width + 6;
            TextRenderer.DrawText(g, parts[1], small, new Point(tx, ty + 1), Blend(five ? Color.White : mc, Color.Gray, 0.3));
            _hits.Add((rect, c));
        }

        if (items.Count == 0 && Message.Length > 0)
        {
            var r = new Rectangle(w / 6, wfTop + 4, w * 2 / 3, wfH - 8);
            TextRenderer.DrawText(g, Message, font, r, Color.FromArgb(150, 160, 185),
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private static string Tail(string s, int n)
    {
        s = s.Trim();
        return s.Length <= n ? s : "…" + s[^n..];
    }

    private static GraphicsPath Rounded(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    // ---------------- mouse ----------------

    private int LabTop => WfTop + WfH;
    private bool OnDivider(Point p) => Math.Abs(p.Y - LabTop) <= 4;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && OnDivider(e.Location)) { _dragDivider = true; _dragged = false; Capture = true; }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragDivider) { _dragDivider = false; Capture = false; }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (_dragged) { _dragged = false; return; }
        if (_menuHandle.Contains(e.Location)) { MenuHandleClicked?.Invoke(); return; }
        foreach (var (r, v) in _hits)
            if (r.Contains(e.Location)) { ChannelClicked?.Invoke(v); return; }
        if (e.Y >= WfTop && e.Y < WfTop + WfH && Hi > Lo) FrequencyClicked?.Invoke(FOf(e.X));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragDivider)
        {
            // drag the waterfall/callsign divider: rows follow the mouse
            int rows = Math.Clamp((int)Math.Round((Height - e.Y - 8) / (double)RowH), 1, 12);
            while (rows > 1 && Height - ScaleH - rows * RowH - 8 < 40) rows--;
            if (rows != Rows || rows != MaxRows) { MaxRows = rows; _dragged = true; RowsChanged?.Invoke(rows); Invalidate(); }
            return;
        }
        Cursor = OnDivider(e.Location) ? Cursors.HSplit : Cursors.Default;
        foreach (var (r, v) in _hits)
        {
            if (!r.Contains(e.Location)) continue;
            if (_tipId != v.Id)
            {
                _tipId = v.Id;
                string head = $"{v.FreqHz / 1000.0:F2} kHz  {v.Mode}  {v.SnrDb:0} dB" + (v.Mode == SigMode.Cw ? $"  {v.Wpm:0} wpm" : "");
                string? country = v.Callsign != null ? CountryOf?.Invoke(v.Callsign) : null;
                if (country != null) head += "\n" + v.Callsign + " — " + country;
                _tip.SetToolTip(this, head + "\n" + SunSkim.Dsp.TextCleaner.Clean(v.Text, null, " ") + L.T("\n(clic = sintonizza ") + (Split ? "VFO B" : "VFO A") + ")");
            }
            return;
        }
        if (_tipId != -1) { _tipId = -1; _tip.SetToolTip(this, ""); }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int step = Math.Sign(e.Delta);
        if ((ModifierKeys & Keys.Control) != 0) ScaleSteps?.Invoke(step);
        else WheelSteps?.Invoke(step);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _wf?.Dispose(); _tip.Dispose(); }
        base.Dispose(disposing);
    }
}
