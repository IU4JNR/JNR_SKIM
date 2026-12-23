using System;
using System.Drawing;
using System.Windows.Forms;

namespace SunSkim;

/// <summary>Shown at the first start of a new version: the changes of this release and of the one before.</summary>
public sealed class WhatsNewForm : Form
{
    public WhatsNewForm(string version)
    {
        Text = L.F("Novità di JNR_SKM V{0}", version);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 520);
        MinimumSize = new Size(480, 320);
        BackColor = Color.FromArgb(20, 23, 31);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 10f);
        ShowInTaskbar = false;
        TopMost = true;

        var box = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
            BackColor = Color.FromArgb(20, 23, 31), ForeColor = Color.Gainsboro, Font = Font
        };
        var head = new Font("Segoe UI", 13f, FontStyle.Bold);
        var sections = WhatsNew.Sections(WhatsNew.Load(L.En), 2);
        foreach (var (title, lines) in sections)
        {
            box.SelectionFont = head;
            box.SelectionColor = Color.FromArgb(110, 190, 255);
            box.AppendText((box.TextLength > 0 ? "\n" : "") + "V" + title + "\n");
            box.SelectionFont = Font;
            box.SelectionColor = Color.Gainsboro;
            foreach (var l in lines)
            {
                string t = l.TrimStart();
                int indent = l.Length - t.Length;
                if (t.StartsWith("- ")) t = (indent > 0 ? "      ◦ " : "  • ") + t[2..];
                box.AppendText(t + "\n");
            }
        }
        if (sections.Count == 0) box.Text = L.T("Nessuna informazione sulle novità.");
        box.SelectionStart = 0;

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 46, 60) };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(8) };
        bottom.Controls.Add(ok);
        var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 4) };
        pad.Controls.Add(box);
        Controls.Add(pad);
        Controls.Add(bottom);
        AcceptButton = ok;
    }
}
