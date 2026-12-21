using System;
using System.Threading;
using System.Windows.Forms;

namespace SunSkim;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, "SunSkim-single-instance", out bool first);
        if (!first)
        {
            MessageBox.Show("SunSkim è già in esecuzione.", "SunSkim", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "SunSkim - errore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Application.Run(new MainForm());
    }
}
