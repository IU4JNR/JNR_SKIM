using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SunSkim;

/// <summary>The "What's new" text: the newest sections of the built-in changelog (English or Italian).</summary>
public static class WhatsNew
{
    /// <summary>The first <paramref name="count"/> "## version" sections of a changelog, each as (title, lines).</summary>
    public static List<(string Title, List<string> Lines)> Sections(string markdown, int count = 2)
    {
        var res = new List<(string, List<string>)>();
        List<string>? cur = null;
        foreach (var raw in markdown.Replace("\r", "").Split('\n'))
        {
            if (raw.StartsWith("## "))
            {
                if (res.Count == count) break;
                cur = new List<string>();
                res.Add((raw[3..].Trim(), cur));
                continue;
            }
            if (cur == null) continue;
            string l = raw.TrimEnd();
            if (l.Length == 0 && (cur.Count == 0 || cur[^1].Length == 0)) continue;
            cur.Add(l.Replace("**", ""));
        }
        foreach (var (_, lines) in res) while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return res;
    }

    public static string Load(bool english)
    {
        try
        {
            using var s = typeof(WhatsNew).Assembly.GetManifestResourceStream(english ? "changelog_en.md" : "changelog_it.md");
            if (s == null) return "";
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
        catch { return ""; }
    }
}
