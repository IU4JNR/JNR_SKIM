using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SunSkim;

public enum HamAlertKind { FiveNnSlice, FiveNnChannel, Wanted, Link, Slow }

/// <summary>
/// Ham Alert: sends alerts to the operator's phone through a Telegram bot. Messages go through a queue on a background
/// thread: one message every few seconds at most, the same alert is not repeated for five minutes, and a message that
/// cannot be delivered (no network) is kept for a few minutes and then dropped.
/// </summary>
public sealed class HamAlert : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly Func<AppSettings> _settings;
    private readonly object _lock = new();
    private readonly LinkedList<(string Text, DateTime T)> _q = new();
    private readonly Dictionary<string, DateTime> _recent = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _signal = new(0);
    private DateTime _lastSent = DateTime.MinValue;
    private Task? _worker;

    /// <summary>Sends one text: (ok, error). Replaceable for tests.</summary>
    public Func<string, string, string, CancellationToken, Task<(bool Ok, string Error)>> Transport { get; set; } = SendTelegramAsync;
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;
    public string LastStatus { get; private set; } = "";
    public int Sent { get; private set; }

    public HamAlert(Func<AppSettings> settings) { _settings = settings; }

    public bool Ready { get { var s = _settings(); return s.HamAlertEnabled && s.HamAlertToken.Length > 10 && s.HamAlertChatId.Length > 0; } }

    private bool KindOn(AppSettings s, HamAlertKind k) => k switch
    {
        HamAlertKind.FiveNnSlice => s.HamAlert5nnSlice,
        HamAlertKind.FiveNnChannel => s.HamAlert5nnChannel,
        HamAlertKind.Wanted => s.HamAlertWanted,
        HamAlertKind.Link => s.HamAlertLink,
        HamAlertKind.Slow => s.HamAlertSlow,
        _ => false
    };

    /// <summary>Queues an alert. <paramref name="key"/> identifies it: the same key is not sent again for five minutes.</summary>
    public bool Notify(HamAlertKind kind, string text, string key)
    {
        var s = _settings();
        if (!Ready || !KindOn(s, kind)) return false;
        var now = Clock();
        lock (_lock)
        {
            foreach (var k in _recent.Where(kv => (now - kv.Value).TotalMinutes > 5).Select(kv => kv.Key).ToList()) _recent.Remove(k);
            if (_recent.ContainsKey(key)) return false;
            _recent[key] = now;
            string prefix = AppSettings.Session > 1 ? $"JNR_SKM #{AppSettings.Session}: " : "JNR_SKM: ";
            _q.AddLast((prefix + text, now));
            while (_q.Count > 30) _q.RemoveFirst();
        }
        EnsureWorker();
        _signal.Release();
        return true;
    }

    private void EnsureWorker()
    {
        lock (_lock) _worker ??= Task.Run(Loop);
    }

    private async Task Loop()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested)
        {
            try { await _signal.WaitAsync(ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
            while (!ct.IsCancellationRequested)
            {
                var s = _settings();
                (string Text, DateTime T)? item = null;
                lock (_lock)
                {
                    var now = Clock();
                    while (_q.First != null && (now - _q.First.Value.T).TotalMinutes > Math.Clamp(s.HamAlertQueueMin, 1, 60)) _q.RemoveFirst();   // too old
                    if (_q.First != null) item = _q.First.Value;
                }
                if (item == null) break;
                double wait = Math.Clamp(s.HamAlertMinIntervalSec, 1, 600) - (Clock() - _lastSent).TotalSeconds;
                if (wait > 0) { try { await Task.Delay(TimeSpan.FromSeconds(wait), ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; } }
                (bool ok, string err) r;
                try { r = await Transport(s.HamAlertToken, s.HamAlertChatId, item.Value.Text, ct).ConfigureAwait(false); }
                catch (Exception ex) { r = (false, ex.Message); }
                _lastSent = Clock();
                if (r.ok)
                {
                    lock (_lock) { if (_q.First != null && _q.First.Value == item.Value) _q.RemoveFirst(); }
                    Sent++; LastStatus = "ok";
                }
                else
                {
                    LastStatus = r.err;
                    try { await Task.Delay(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }   // keep it, try again
                }
            }
        }
    }

    public int Pending { get { lock (_lock) return _q.Count; } }

    /// <summary>Sends a test message now, outside the queue.</summary>
    public async Task<(bool Ok, string Error)> TestAsync(string token, string chatId)
    {
        if (token.Length < 10) return (false, "token");
        if (chatId.Length == 0) return (false, "chat id");
        return await Transport(token, chatId, "JNR_SKM: Ham Alert OK \u2714", CancellationToken.None).ConfigureAwait(false);
    }

    public static async Task<(bool Ok, string Error)> SendTelegramAsync(string token, string chatId, string text, CancellationToken ct)
    {
        try
        {
            using var body = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("chat_id", chatId),
                new KeyValuePair<string, string>("text", text),
                new KeyValuePair<string, string>("disable_web_page_preview", "true"),
            });
            using var resp = await Http.PostAsync($"https://api.telegram.org/bot{token}/sendMessage", body, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode) return (true, "");
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (false, DescribeError((int)resp.StatusCode, json));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    internal static string DescribeError(int status, string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.TryGetProperty("description", out var de)) return $"{status}: {de.GetString()}";
        }
        catch { }
        return status.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Finds the chat id of the last message sent to the bot (getUpdates).</summary>
    public static async Task<(string? ChatId, string Error)> FindChatIdAsync(string token)
    {
        try
        {
            using var resp = await Http.GetAsync($"https://api.telegram.org/bot{token}/getUpdates").ConfigureAwait(false);
            string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return (null, DescribeError((int)resp.StatusCode, json));
            return ParseChatId(json);
        }
        catch (Exception ex) { return (null, ex.Message); }
    }

    internal static (string? ChatId, string Error) ParseChatId(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            string? found = null;
            if (d.RootElement.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Array)
                foreach (var u in res.EnumerateArray())
                    foreach (var name in new[] { "message", "channel_post", "edited_message" })
                        if (u.TryGetProperty(name, out var m) && m.TryGetProperty("chat", out var c) && c.TryGetProperty("id", out var id))
                            found = id.GetRawText();
            return found != null ? (found, "") : (null, "no message");
        }
        catch (Exception ex) { return (null, ex.Message); }
    }

    /// <summary>True if the call matches one of the wanted calls or prefixes ("ZA, VP8 3Y0 K1ABC;P5*").</summary>
    public static bool IsWanted(string call, string list)
    {
        if (string.IsNullOrWhiteSpace(list) || string.IsNullOrEmpty(call)) return false;
        call = call.ToUpperInvariant();
        foreach (var raw in list.Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string t = raw.Trim().TrimEnd('*').ToUpperInvariant();
            if (t.Length >= 2 && call.StartsWith(t, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    public void Dispose() { _cts.Cancel(); }
}
