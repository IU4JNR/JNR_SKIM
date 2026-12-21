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
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JNR_SKM", "MASTER.DTA");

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

    /// <summary>Download the database to <paramref name="path"/> and load it.
    /// Uses browser-like headers (some servers refuse unknown clients) and falls back to MASTER.SCP.</summary>
    public static async Task<MasterDb> DownloadAsync(string url, string path, CancellationToken ct = default)
    {
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
        http.DefaultRequestHeaders.Accept.ParseAdd("*/*");

        var urls = new List<string> { url };
        if (url.EndsWith(".DTA", StringComparison.OrdinalIgnoreCase))
            urls.Add(url[..^4] + (char.IsUpper(url[^1]) ? ".SCP" : ".scp"));

        string lastError = "";
        foreach (var u in urls)
        {
            try
            {
                using var resp = await http.GetAsync(u, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) { lastError = $"{u}: HTTP {(int)resp.StatusCode}"; continue; }
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                if (LooksLikeHtml(bytes)) { lastError = $"{u}: " + L.T("il server ha restituito una pagina web invece del file"); continue; }
                var db = Parse(bytes, u, DateTime.Now);
                if (db.Count < 1000) { lastError = $"{u}: " + L.F("{0:N0} byte, solo {1} nominativi riconosciuti", bytes.Length, db.Count); continue; }
                string target = u.EndsWith(".SCP", StringComparison.OrdinalIgnoreCase) ? Path.ChangeExtension(path, ".SCP") : path;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string tmp = target + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
                File.Move(tmp, target, true);
                return Parse(bytes, target, DateTime.Now);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = $"{u}: {ex.Message}";
            }
        }
        throw new InvalidDataException(lastError);
    }

    private static bool LooksLikeHtml(byte[] b)
    {
        int n = Math.Min(b.Length, 512);
        var head = System.Text.Encoding.ASCII.GetString(b, 0, n).TrimStart().ToLowerInvariant();
        return head.StartsWith("<!doctype") || head.StartsWith("<html") || head.Contains("<head");
    }

    /// <summary>Loads the configured file, or the .SCP saved by the fallback download.</summary>
    public static MasterDb? LoadDefault(string path) =>
        LoadFile(path) ?? LoadFile(Path.ChangeExtension(path, ".SCP"));
}
