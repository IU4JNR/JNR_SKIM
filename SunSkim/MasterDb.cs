using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Super Check Partial database (MASTER.DTA / MASTER.SCP). Calls are extracted as tokens of
/// [A-Z0-9/], which works both for the binary CT/N1MM .DTA format and the plain text .SCP format.
/// </summary>
public sealed class MasterDb
{
    public const string DefaultUrl = "https://www.supercheckpartial.com/MASTER.DTA";

    private readonly HashSet<string> _calls;
    public int Count => _calls.Count;
    public string Source { get; }
    public DateTime FileDate { get; }

    private MasterDb(HashSet<string> calls, string source, DateTime date)
    {
        _calls = calls; Source = source; FileDate = date;
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunSkim", "MASTER.DTA");

    public bool Contains(string call)
    {
        if (string.IsNullOrEmpty(call)) return false;
        call = call.ToUpperInvariant();
        if (_calls.Contains(call)) return true;
        if (call.IndexOf('/') >= 0)
        {
            // portable / prefixed calls: check the longest part that looks like a call
            string best = "";
            foreach (var part in call.Split('/'))
                if (part.Length > best.Length && HasLetterAndDigit(part)) best = part;
            return best.Length >= 3 && _calls.Contains(best);
        }
        return false;
    }

    private static bool HasLetterAndDigit(string s)
    {
        bool l = false, d = false;
        foreach (char c in s) { if (c >= 'A' && c <= 'Z') l = true; else if (c >= '0' && c <= '9') d = true; }
        return l && d;
    }

    public static MasterDb Parse(byte[] data, string source, DateTime date)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var sb = new System.Text.StringBuilder();
        bool comment = false;
        void Flush()
        {
            if (sb.Length >= 3 && sb.Length <= 15)
            {
                string t = sb.ToString();
                if (HasLetterAndDigit(t) && t[0] != '/' && t[^1] != '/') set.Add(t);
            }
            sb.Clear();
        }
        foreach (byte b in data)
        {
            char c = (char)b;
            if (c == '#' && sb.Length == 0) comment = true;   // .SCP comment lines
            if (c == '\n' || c == '\r') { comment = false; Flush(); continue; }
            if (comment) continue;
            if (c >= 'a' && c <= 'z') c = (char)(c - 32);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '/') sb.Append(c);
            else Flush();
        }
        Flush();
        return new MasterDb(set, source, date);
    }

    public static MasterDb? LoadFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var db = Parse(File.ReadAllBytes(path), path, File.GetLastWriteTime(path));
            return db.Count > 100 ? db : null;
        }
        catch { return null; }
    }

    /// <summary>Download the database to <paramref name="path"/> and load it.</summary>
    public static async Task<MasterDb> DownloadAsync(string url, string path, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SunSkim");
        var bytes = await http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
        var db = Parse(bytes, url, DateTime.Now);
        if (db.Count < 1000) throw new InvalidDataException($"File non valido ({db.Count} nominativi)");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
        File.Move(tmp, path, true);
        return Parse(bytes, path, DateTime.Now);
    }
}
