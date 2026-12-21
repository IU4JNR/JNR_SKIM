using System;
using System.Threading;
using System.Windows.Forms;

namespace SunSkim;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, "JNR_SKM-single-instance", out bool first);
        if (!first)
        {
            MessageBox.Show("JNR_SKM è già in esecuzione.", "JNR_SKM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "JNR_SKM - errore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Application.Run(new MainForm());
    }
}
