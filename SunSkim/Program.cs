using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace SunSkim;

internal static class Program
{
    private const int MaxSessions = 9;

    [STAThread]
    private static void Main(string[] args)
    {
        L.Init(AppSettings.PeekLanguage());

        // each running copy takes the first free session number (1..9) and keeps its own settings
        int wanted = 0;
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] is "--sessione" or "--session" or "-s" && int.TryParse(args[i + 1], out int n)) wanted = n;

        Mutex? mine = null;
        var candidates = new List<int>();
        if (wanted >= 1 && wanted <= MaxSessions) candidates.Add(wanted);
        else for (int i = 1; i <= MaxSessions; i++) candidates.Add(i);
        foreach (int i in candidates)
        {
            var m = new Mutex(true, $"JNR_SKM-session-{i}", out bool created);
            if (created) { mine = m; AppSettings.Session = i; break; }
            m.Dispose();
        }
        if (mine == null)
        {
            MessageBox.Show(wanted > 0 ? L.F("La sessione {0} di JNR_SKM è già aperta.", wanted) : L.F("Sono già aperte {0} sessioni di JNR_SKM.", MaxSessions),
                "JNR_SKM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        L.Init(AppSettings.Load().Language);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, L.T("JNR_SKM - errore"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Application.Run(new MainForm());
        GC.KeepAlive(mine);
        mine.ReleaseMutex();
    }
}
