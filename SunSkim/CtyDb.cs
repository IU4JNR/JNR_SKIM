using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Country (DXCC entity) lookup from a cty.dat file (AD1C, country-files.com): exact calls first,
/// then the longest matching prefix. WAE-only entities (primary prefix with '*') are skipped, so
/// IT9 gives Italy and not Sicily.
/// </summary>
public sealed class CtyDb
{
    public const string DefaultUrl = "https://www.country-files.com/cty/cty.dat";

    public sealed record Entity(string Name, string Prefix, string Continent, int Cq, int Itu)
    {
        public override string ToString() => $"{Name} ({Prefix})";
    }

    private readonly Dictionary<string, Entity> _exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entity> _prefix = new(StringComparer.Ordinal);
    private int _maxLen;
    public List<Entity> Entities { get; } = new();
    public string Version { get; private set; } = "";
    public string Source { get; private set; } = "";

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JNR_SKM", "cty.dat");

    private static readonly Regex Modifiers = new(@"\(.*?\)|\[.*?\]|<.*?>|\{.*?\}|~.*?~", RegexOptions.Compiled);
    private static readonly HashSet<string> IgnoredSuffixes = new(StringComparer.Ordinal)
    { "P", "M", "MM", "AM", "QRP", "A", "B", "LH", "R", "J", "N", "T", "NAVY" };

    public static CtyDb Parse(string text, string source = "")
    {
        var db = new CtyDb { Source = source };
        Entity? current = null;
        bool skip = false;
        var block = new StringBuilder();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            if (raw.Length == 0) continue;
            if (!char.IsWhiteSpace(raw[0]))
            {
                var f = raw.Split(':');
                if (f.Length < 8) { current = null; continue; }
                string pfx = f[7].Trim();
                skip = pfx.StartsWith("*");
                current = new Entity(f[0].Trim(), pfx.TrimStart('*'), f[3].Trim(),
                    int.TryParse(f[1].Trim(), out int cq) ? cq : 0, int.TryParse(f[2].Trim(), out int itu) ? itu : 0);
                if (!skip) db.Entities.Add(current);
                block.Clear();
                continue;
            }
            if (current == null) continue;
            block.Append(raw.Trim());
            if (!raw.TrimEnd().EndsWith(";")) continue;
            foreach (var tok in block.ToString().TrimEnd(';').Split(','))
            {
                string t = Modifiers.Replace(tok.Trim(), "").ToUpperInvariant();
                if (t.Length == 0) continue;
                if (t.StartsWith("="))
                {
                    t = t[1..];
                    if (t.StartsWith("VER")) { db.Version = t[3..]; continue; }
                    if (!skip) db._exact[t] = current;
                }
                else if (!skip)
                {
                    db._prefix[t] = current;
                    if (t.Length > db._maxLen) db._maxLen = t.Length;
                }
            }
            block.Clear();
        }
        db.Entities.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return db;
    }

    public Entity? Lookup(string? call)
    {
        if (string.IsNullOrWhiteSpace(call)) return null;
        call = call.Trim().ToUpperInvariant();
        if (_exact.TryGetValue(call, out var e)) return e;
        string key = call;
        if (call.Contains('/'))
        {
            var parts = call.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            while (parts.Count > 1 && (IgnoredSuffixes.Contains(parts[^1]) || (parts[^1].Length == 1 && char.IsDigit(parts[^1][0]))))
                parts.RemoveAt(parts.Count - 1);
            if (parts.Count == 1) key = parts[0];
            else if (parts.Count >= 2) key = parts[0].Length <= parts[1].Length ? parts[0] : parts[1];
            if (_exact.TryGetValue(key, out e)) return e;
        }
        for (int len = Math.Min(key.Length, _maxLen); len >= 1; len--)
            if (_prefix.TryGetValue(key[..len], out e)) return e;
        return null;
    }

    public static CtyDb? LoadFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var db = Parse(File.ReadAllText(path), path);
            return db.Entities.Count > 100 ? db : null;
        }
        catch { return null; }
    }

    /// <summary>The copy built into the program (used until a newer file is downloaded).</summary>
    public static CtyDb? LoadEmbedded()
    {
        try
        {
            using var s = typeof(CtyDb).Assembly.GetManifestResourceStream("cty.dat");
            if (s == null) return null;
            using var r = new StreamReader(s);
            return Parse(r.ReadToEnd(), "built-in");
        }
        catch { return null; }
    }

    public static CtyDb? LoadDefault(string path) => LoadFile(path) ?? LoadEmbedded();

    public static async Task<CtyDb> DownloadAsync(string url, string path, CancellationToken ct = default)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = true, AutomaticDecompression = System.Net.DecompressionMethods.All };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
        string text = await http.GetStringAsync(url, ct).ConfigureAwait(false);
        var db = Parse(text, path);
        if (db.Entities.Count < 100) throw new InvalidDataException(L.F("File non valido ({0} country)", db.Entities.Count));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path + ".tmp", text, ct).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
        return db;
    }
}

/// <summary>Named lists of approved countries (e.g. one per contest), shared by all sessions.</summary>
public static class CountryPresets
{
    public static string PathFor => Path.Combine(AppSettings.Dir, "country_presets.json");

    public static SortedDictionary<string, List<string>> Load(string? path = null)
    {
        try
        {
            path ??= PathFor;
            if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
            var d = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path));
            return new SortedDictionary<string, List<string>>(d ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    public static void Save(SortedDictionary<string, List<string>> presets, string? path = null)
    {
        path ??= PathFor;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", System.Text.Json.JsonSerializer.Serialize(presets, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".tmp", path, true);
    }
}
