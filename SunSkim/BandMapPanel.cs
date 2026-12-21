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
/// Vertical band map: frequency runs top (high) to bottom (low). On the left a scrolling waterfall,
/// then the frequency scale, then one coloured label per decoded station.
/// </summary>
public sealed class BandMapPanel : Control
{
    public double Lo { get; set; } = 14_025_500;
    public double Hi { get; set; } = 14_027_500;
    public double VfoA { get; set; }
    public double VfoB { get; set; }
    public bool Split { get; set; }
    public IReadOnlyList<ChannelView> Channels { get; set; } = Array.Empty<ChannelView>();
    public Color CwColor { get; set; } = Color.FromArgb(64, 224, 112);
    public Color RttyColor { get; set; } = Color.FromArgb(64, 200, 255);
    public Color FiveNnColor { get; set; } = Color.FromArgb(255, 48, 48);
    public double FiveNnHoldSec { get; set; } = 20;
    public string Message { get; set; } = "";

    public event Action<ChannelView>? ChannelClicked;
    public event Action<int>? WheelSteps;

    private Bitmap? _wf;
    private double _wfLo, _wfHi;
    private readonly int[] _palette = BuildPalette();
    private readonly List<(Rectangle r, ChannelView v)> _hits = new();
    private readonly ToolTip _tip = new() { InitialDelay = 400, ReshowDelay = 100, AutoPopDelay = 15000 };
    private int _tipId = -1;

    public BandMapPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(10, 12, 16);
        ForeColor = Color.Gainsboro;
    }

    private int WfWidth => Math.Clamp(Width * 22 / 100, 30, 170);
    private const int ScaleW = 58;
    private int LabelsX => WfWidth + ScaleW + 14;

    private float YOf(double f)
    {
        if (Hi <= Lo) return 0;
        return (float)((Hi - f) / (Hi - Lo) * (Height - 1));
    }

    // ---------------- waterfall ----------------

    public void AddSpectrum(SpectrumFrame fr)
    {
        int w = WfWidth, h = Height;
        if (w < 2 || h < 2) return;
        if (_wf == null || _wf.Width != w || _wf.Height != h || _wfLo != Lo || _wfHi != Hi)
        {
            _wf?.Dispose();
            _wf = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(_wf)) g.Clear(Color.Black);
            _wfLo = Lo; _wfHi = Hi;
        }
        var data = _wf.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        try
        {
            int stride = data.Stride / 4;
            var row = new int[stride];
            int n = fr.Db.Length;
            double f0 = fr.CenterHz - fr.BinHz * (n / 2);
            double hzPerPx = (Hi - Lo) / h;
            for (int y = 0; y < h; y++)
            {
                IntPtr p = data.Scan0 + y * data.Stride;
                Marshal.Copy(p, row, 0, w);
                Array.Copy(row, 1, row, 0, w - 1); // scroll left
                double fTop = Hi - y * hzPerPx, fBot = fTop - hzPerPx;
                int b0 = (int)Math.Floor((fBot - f0) / fr.BinHz), b1 = (int)Math.Ceiling((fTop - f0) / fr.BinHz);
                float v = -999;
                if (b1 >= 0 && b0 < n)
                {
                    b0 = Math.Max(0, b0); b1 = Math.Min(n - 1, Math.Max(b0, b1));
                    for (int b = b0; b <= b1; b++) v = Math.Max(v, fr.Db[b]);
                }
                double rel = v <= -998 ? 0 : (v - fr.NoiseDb + 3) / 33.0;
                if (!double.IsFinite(rel)) rel = 0;
                int idx = (int)Math.Clamp(rel * 255, 0, 255);
                row[w - 1] = _palette[idx];
                Marshal.Copy(row, 0, p, w);
            }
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
        int h = Height, wfw = WfWidth;
        if (h < 10 || Hi <= Lo) return;

        if (_wf != null && _wf.Height == h && _wfLo == Lo && _wfHi == Hi) g.DrawImageUnscaled(_wf, 0, 0);
        else g.FillRectangle(Brushes.Black, 0, 0, wfw, h);

        using var font = new Font(Font.FontFamily, Font.Size, FontStyle.Regular);
        using var small = new Font(Font.FontFamily, Math.Max(6.5f, Font.Size - 1.5f), FontStyle.Regular);
        using var bold = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);

        // scale
        int sx = wfw;
        using (var sb = new SolidBrush(Color.FromArgb(22, 26, 34))) g.FillRectangle(sb, sx, 0, ScaleW, h);
        double span = Hi - Lo;
        double[] steps = { 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000, 10000 };
        double minPx = small.Height * 2.2;
        double step = steps.FirstOrDefault(s => s / span * h >= minPx);
        if (step == 0) step = 10000;
        using var tickPen = new Pen(Color.FromArgb(110, 120, 140));
        using var gridPen = new Pen(Color.FromArgb(28, 255, 255, 255));
        for (double f = Math.Ceiling(Lo / step) * step; f <= Hi; f += step)
        {
            float y = YOf(f);
            g.DrawLine(tickPen, sx, y, sx + 6, y);
            g.DrawLine(gridPen, sx + ScaleW, y, Width, y);
            string txt = (f / 1000.0).ToString(step >= 1000 ? "F0" : step >= 100 ? "F1" : "F2", CultureInfo.InvariantCulture);
            TextRenderer.DrawText(g, txt, small, new Point(sx + 8, (int)y - small.Height / 2), Color.FromArgb(170, 180, 200));
        }

        // VFO markers
        void Marker(double f, Color c, string tag)
        {
            if (f < Lo || f > Hi || f <= 0) return;
            float y = YOf(f);
            using var p = new Pen(c, 2) { DashStyle = DashStyle.Dash };
            g.DrawLine(p, 0, y, Width, y);
            TextRenderer.DrawText(g, tag, small, new Point(2, (int)y - small.Height - 1), c);
        }
        Marker(VfoA, Color.Gold, "A");
        if (Split) Marker(VfoB, Color.OrangeRed, "B (TX)");

        // channel labels
        _hits.Clear();
        double now5 = FiveNnHoldSec;
        var items = Channels.Where(c => c.Visible && c.FreqHz >= Lo && c.FreqHz <= Hi).ToList();
        int rowH = font.Height + 6;
        int maxRows = Math.Max(1, h / rowH);
        if (items.Count > maxRows) items = items.OrderByDescending(c => c.FiveNnAgo < now5).ThenByDescending(c => c.SnrDb).Take(maxRows).ToList();
        items = items.OrderByDescending(c => c.FreqHz).ToList();
        var ys = new float[items.Count];
        float prev = float.MinValue;
        for (int i = 0; i < items.Count; i++)
        {
            float want = YOf(items[i].FreqHz) - rowH / 2f;
            ys[i] = Math.Max(want, prev + rowH);
            prev = ys[i];
        }
        float limit = h - rowH;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (ys[i] > limit) ys[i] = limit;
            limit = ys[i] - rowH;
        }
        for (int i = 0; i < items.Count; i++) if (ys[i] < 0) ys[i] = 0;

        int lx = LabelsX, lw = Width - lx - 3;
        bool blink = (Environment.TickCount / 350) % 2 == 0;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < items.Count; i++)
        {
            var c = items[i];
            bool five = c.FiveNnAgo < now5;
            bool stale = c.LastCharAgo > 15;
            Color mc = c.Mode == SigMode.Cw ? CwColor : RttyColor;
            if (stale) mc = Blend(mc, Color.Gray, 0.6);
            float fy = YOf(c.FreqHz);
            var rect = new Rectangle(lx, (int)ys[i], Math.Max(10, lw), rowH - 2);

            using (var lp = new Pen(Color.FromArgb(180, five ? FiveNnColor : mc), five ? 2f : 1f))
            {
                g.DrawLine(lp, wfw - 8, fy, wfw + ScaleW, fy);
                g.DrawLine(lp, wfw + ScaleW, fy, lx, rect.Top + rect.Height / 2f);
            }

            Color bg = five
                ? (blink ? FiveNnColor : Blend(FiveNnColor, Color.Black, 0.55))
                : Color.FromArgb(255, Blend(mc, Color.FromArgb(14, 16, 22), 0.82));
            using (var path = Rounded(rect, 5))
            using (var bb = new SolidBrush(bg))
            using (var bp = new Pen(five ? Color.Yellow : mc, five ? 2f : 1f))
            {
                g.FillPath(bb, path);
                g.DrawPath(bp, path);
            }

            Color fg = five ? Color.White : mc;
            string fTxt = (c.FreqHz / 1000.0).ToString("F2", CultureInfo.InvariantCulture);
            int x = rect.Left + 4, ty = rect.Top + (rect.Height - font.Height) / 2;
            TextRenderer.DrawText(g, fTxt, font, new Point(x, ty), fg);
            x += TextRenderer.MeasureText(g, fTxt, font, Size.Empty, TextFormatFlags.NoPadding).Width + 6;
            string call = c.Callsign ?? (five ? "5NN" : "");
            if (call.Length > 0)
            {
                TextRenderer.DrawText(g, call, bold, new Point(x, ty), five ? Color.Yellow : Color.White);
                x += TextRenderer.MeasureText(g, call, bold, Size.Empty, TextFormatFlags.NoPadding).Width + 6;
            }
            string tag = c.Mode == SigMode.Cw ? $"{c.Wpm:0}" : "RY";
            TextRenderer.DrawText(g, tag, small, new Point(x, ty + 1), Blend(fg, Color.Gray, 0.4));
            x += TextRenderer.MeasureText(g, tag, small, Size.Empty, TextFormatFlags.NoPadding).Width + 6;

            int avail = rect.Right - x - 4;
            if (avail > 20 && c.Text.Length > 0)
            {
                string tail = FitTail(g, c.Text.TrimEnd(), font, avail);
                TextRenderer.DrawText(g, tail, font, new Point(x, ty), five ? Color.White : Blend(fg, Color.White, 0.35));
            }
            _hits.Add((rect, c));
        }

        if (items.Count == 0 && Message.Length > 0)
        {
            var r = new Rectangle(LabelsX, h / 2 - 120, Math.Max(10, Width - LabelsX - 6), 240);
            TextRenderer.DrawText(g, Message, font, r, Color.FromArgb(130, 140, 160),
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private static string FitTail(Graphics g, string s, Font f, int width)
    {
        if (TextRenderer.MeasureText(g, s, f, Size.Empty, TextFormatFlags.NoPadding).Width <= width) return s;
        int lo = 0, hi = s.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            string t = "…" + s[mid..];
            if (TextRenderer.MeasureText(g, t, f, Size.Empty, TextFormatFlags.NoPadding).Width <= width) hi = mid;
            else lo = mid + 1;
        }
        return lo >= s.Length ? "" : "…" + s[lo..];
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

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (var (r, v) in _hits)
            if (r.Contains(e.Location)) { ChannelClicked?.Invoke(v); return; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        foreach (var (r, v) in _hits)
        {
            if (!r.Contains(e.Location)) continue;
            if (_tipId != v.Id)
            {
                _tipId = v.Id;
                string head = $"{v.FreqHz / 1000.0:F2} kHz  {v.Mode}  {v.SnrDb:0} dB" + (v.Mode == SigMode.Cw ? $"  {v.Wpm:0} wpm" : "");
                _tip.SetToolTip(this, head + "\n" + v.Text + L.T("\n(clic = sintonizza ") + (Split ? "VFO B" : "VFO A") + ")");
            }
            return;
        }
        if (_tipId != -1) { _tipId = -1; _tip.SetToolTip(this, ""); }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        WheelSteps?.Invoke(Math.Sign(e.Delta));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _wf?.Dispose(); _tip.Dispose(); }
        base.Dispose(disposing);
    }
}
