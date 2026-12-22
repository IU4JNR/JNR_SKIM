using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

/// <summary>
/// Checks for new versions: the program (latest public release on GitHub) and the data files
/// (MASTER.DTA, cty.dat) by comparing the server's Last-Modified/size with the local copy.
/// </summary>
public static class UpdateChecker
{
    public const string ReleasesApi = "https://api.github.com/repos/IU4JNR/JNR_SKIM/releases/latest";
    public const string ReleasesPage = "https://github.com/IU4JNR/JNR_SKIM/releases/latest";

    public sealed record Release(string Tag, Version Version, string Display, string PageUrl, string? SetupUrl, string? SetupName);

    public static HttpClient NewClient(int timeoutSec = 30)
    {
        var h = new HttpClientHandler { AllowAutoRedirect = true, AutomaticDecompression = System.Net.DecompressionMethods.All };
        var c = new HttpClient(h) { Timeout = TimeSpan.FromSeconds(timeoutSec) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) JNR_SKM");
        return c;
    }

    /// <summary>"JNR_SKM_V1.1.0", "V1.2", "1.0.2-beta1" → 1.1.0 / 1.2 / 1.0.2 (pre-release suffix ignored).</summary>
    public static Version? ParseVersion(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        int i = s.LastIndexOfAny(new[] { 'V', 'v' });
        string t = i >= 0 ? s[(i + 1)..] : s;
        int cut = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) t = t[..cut];
        var parts = t.Split('.').Select(p => int.TryParse(p, out int n) ? n : -1).ToList();
        if (parts.Count == 0 || parts.Any(n => n < 0)) return null;
        while (parts.Count < 3) parts.Add(0);
        return new Version(parts[0], parts[1], parts[2]);
    }

    /// <summary>True when the release is newer; a beta of the same number counts as older than the final.</summary>
    public static bool IsNewer(Version remote, string currentDisplay)
    {
        var cur = ParseVersion(currentDisplay) ?? new Version(0, 0, 0);
        int c = remote.CompareTo(cur);
        return c > 0 || (c == 0 && currentDisplay.Contains('-'));
    }

    public static Release? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
        if (r.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
        string tag = r.GetProperty("tag_name").GetString() ?? "";
        var ver = ParseVersion(tag);
        if (ver == null) return null;
        string page = r.TryGetProperty("html_url", out var u) ? u.GetString() ?? ReleasesPage : ReleasesPage;
        string? setup = null, name = null;
        if (r.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                string n = a.GetProperty("name").GetString() ?? "";
                if (n.EndsWith("_Setup.exe", StringComparison.OrdinalIgnoreCase))
                { setup = a.GetProperty("browser_download_url").GetString(); name = n; break; }
            }
        string disp = tag.Contains('V') ? tag[(tag.LastIndexOf('V') + 1)..] : tag;
        return new Release(tag, ver, disp, page, setup, name);
    }

    public static async Task<Release?> LatestReleaseAsync(CancellationToken ct = default)
    {
        using var http = NewClient();
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        string json = await http.GetStringAsync(ReleasesApi, ct).ConfigureAwait(false);
        return ParseRelease(json);
    }

    /// <summary>Downloads the installer into %TEMP% and returns its path.</summary>
    public static async Task<string> DownloadSetupAsync(Release r, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (r.SetupUrl == null) throw new InvalidOperationException("No installer in the release");
        string path = Path.Combine(Path.GetTempPath(), r.SetupName ?? "JNR_SKM_Setup.exe");
        using var http = NewClient(600);
        using var resp = await http.GetAsync(r.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? 0;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var dst = File.Create(path + ".part"))
        {
            var buf = new byte[81920]; long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                done += n;
                if (total > 0) progress?.Report((int)(done * 100 / total));
            }
        }
        var len = new FileInfo(path + ".part").Length;
        if (len < 1_000_000 || (total > 0 && len != total)) throw new InvalidDataException("Incomplete download");
        File.Move(path + ".part", path, true);
        return path;
    }

    /// <summary>
    /// Is the file on the server newer than the local copy? Uses Last-Modified (and size) from a HEAD
    /// request. Returns null when the server gives no usable answer.
    /// </summary>
    public static async Task<bool?> RemoteIsNewerAsync(string url, string localPath, CancellationToken ct = default)
    {
        if (!File.Exists(localPath)) return true;
        try
        {
            using var http = NewClient(20);
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var lm = resp.Content.Headers.LastModified;
            long? size = resp.Content.Headers.ContentLength;
            var local = new FileInfo(localPath);
            if (lm != null) return lm.Value.UtcDateTime > local.LastWriteTimeUtc.AddMinutes(1);
            if (size is > 0 && size.Value != local.Length) return true;
            return null;
        }
        catch { return null; }
    }
}
