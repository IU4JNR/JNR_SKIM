using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SunSkim.Dsp;

/// <summary>Finds callsigns and 5NN / 599 reports in a decoded character stream.</summary>
public sealed class TextAnalyzer
{
    private static readonly Regex CallRx = new(
        @"^(?:[A-Z0-9]{1,4}/)?(?:[A-Z]{1,2}|[0-9][A-Z]|[A-Z][0-9])[0-9]{1,2}[A-Z]{1,4}(?:/[A-Z0-9]{1,4})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> NotCalls = new(StringComparer.Ordinal)
    {
        "5NN", "599", "TU", "CQ", "TEST", "DE", "QRZ", "UP", "NR", "73", "TNX", "AGN", "QSL", "RR", "ENN", "5NNN"
    };
    private static readonly HashSet<string> Introducers = new(StringComparer.Ordinal)
    {
        "DE", "CQ", "TEST", "QRZ", "TU", "CQTEST"
    };

    private readonly StringBuilder _word = new();
    private readonly StringBuilder _tail = new();
    private string _prevWord = "";
    private readonly Dictionary<string, double> _score = new(StringComparer.Ordinal);
    private static readonly string[] TailWords = { "DE", "KN", "BK", "TU", "K", "R" };
    private static readonly string[] HeadWords = { "DE", "CQ", "TU", "R" };

    public string? Callsign { get; private set; }
    /// <summary>Best reading so far that is not confirmed yet (shown with a blinking box until it is).</summary>
    public string? Candidate { get; private set; }
    /// <summary>The call this channel showed before the last change (to delete its spot).</summary>
    public string? PreviousCallsign { get; private set; }
    /// <summary>Optional check that the prefix belongs to a real country (cty.dat).</summary>
    public Func<string, bool>? IsValidPrefix { get; set; }
    /// <summary>Current vote for a reading (for tests and the tooltip).</summary>
    public double ScoreOf(string call) => _score.TryGetValue(call, out var v) ? v : 0;
    public int RepeatsRequired { get; set; } = 2;
    /// <summary>Optional lookup (e.g. MASTER.DTA): a known call is confirmed at first copy.</summary>
    public Func<string, bool>? IsKnown { get; set; }
    public bool OnlyKnown { get; set; }
    public Func<bool>? OnlyKnownNow { get; set; }

    /// <summary>Feeds a character. Returns flags for a new 5NN report and a new/changed callsign.</summary>
    public void Feed(char c, out bool fiveNn, out bool newCall)
    {
        fiveNn = false; newCall = false;
        c = char.ToUpperInvariant(c);
        _tail.Append(c);
        if (_tail.Length > 8) _tail.Remove(0, _tail.Length - 8);
        string t = _tail.ToString();
        if (t.EndsWith("5NN", StringComparison.Ordinal) || t.EndsWith("599", StringComparison.Ordinal))
        {
            // avoid double trigger on "5NNN"
            fiveNn = !(t.Length >= 4 && (t.EndsWith("5NNN", StringComparison.Ordinal) || t.EndsWith("5999", StringComparison.Ordinal)));
        }

        if (c == ' ')
        {
            if (_word.Length > 0)
            {
                string w = _word.ToString();
                _word.Clear();
                newCall = Evaluate(w);
                _prevWord = w;
            }
        }
        else
        {
            if (_word.Length < 14) _word.Append(c);
        }
    }

    private bool Known(string w) => IsKnown?.Invoke(w) ?? false;

    /// <summary>Plausible call: matches the pattern and, when cty.dat is loaded, has a real prefix.</summary>
    private bool Shape(string w) => w.Length >= 3 && w.Length <= 13 && !NotCalls.Contains(w) && CallRx.IsMatch(w) &&
                                    (IsValidPrefix == null || IsValidPrefix(w));

    /// <summary>Words glued to the call ("EA5AAFK", "DF1XCDE", "DEIK2ABC"): keep the call alone.</summary>
    private string Unglue(string w)
    {
        if (Known(w) || _score.ContainsKey(w)) return w;
        foreach (var t in TailWords)
            if (w.Length > t.Length + 3 && w.EndsWith(t, StringComparison.Ordinal))
            {
                string b = w[..^t.Length];
                if (Known(b) || _score.ContainsKey(b) || (Shape(b) && !Shape(w))) return b;
            }
        foreach (var h in HeadWords)
            if (w.Length > h.Length + 3 && w.StartsWith(h, StringComparison.Ordinal))
            {
                string b = w[h.Length..];
                if (Known(b) || _score.ContainsKey(b) || (Shape(b) && !Shape(w))) return b;
            }
        return w;
    }

    /// <summary>
    /// A partial or busted copy of a longer call: "I8EYP" or "IZ8E" or "IZ8P" of "IZ8EYP",
    /// "SV4I" or "V4RTG" of "SV4RTG", "G3PC" of "G3PDH".
    /// </summary>
    public static bool IsFragment(string s, string l)
    {
        if (s.Length >= l.Length || s.Length < 2) return false;
        if (s.Length >= 3 && l.Contains(s, StringComparison.Ordinal)) return true;
        if (s.Length == l.Length - 1)
            for (int k = 0; k < l.Length; k++)
                if (string.CompareOrdinal(l, 0, s, 0, k) == 0 && string.CompareOrdinal(l, k + 1, s, k, s.Length - k) == 0) return true;
        int p = 0;
        while (p < s.Length && s[p] == l[p]) p++;
        if (p >= 3 && s.Length <= p + 1) return true;                              // right prefix, then garbage
        int q = 0;
        while (q < s.Length && s[s.Length - 1 - q] == l[l.Length - 1 - q]) q++;
        return q >= 3 && s.Length <= q + 1;                                         // lost the start
    }

    private double Rank(string c)
    {
        double r = ScoreOf(c) + (Known(c) ? 1.5 : 0);
        foreach (var (f, v) in _score)
            if (f != c && (IsFragment(f, c) || IsGlued(f, c)) && !IsGlued(c, f) && !(Known(f) && !Known(c))) r += 0.7 * v;
        return r;
    }

    private static bool IsGlued(string longer, string shorter) =>
        longer.Length > shorter.Length && ((longer.StartsWith(shorter, StringComparison.Ordinal) && TailWords.Contains(longer[shorter.Length..])) ||
                                           (longer.EndsWith(shorter, StringComparison.Ordinal) && HeadWords.Contains(longer[..^shorter.Length])));

    /// <summary>Two readings of the same station: identical, one character different, or one a fragment of the other.</summary>
    public static bool Related(string a, string b)
    {
        if (a == b) return true;
        if (IsFragment(a, b) || IsFragment(b, a)) return true;
        if (a.Length != b.Length || a.Length < 4) return false;
        int d = 0;
        for (int k = 0; k < a.Length; k++) if (a[k] != b[k] && ++d > 1) return false;
        return true;
    }

    /// <summary>
    /// Every plausible reading is a vote. Readings of the same station are pooled on the best one
    /// (the longest, the one in MASTER.DTA, the one already voted most), so the most sensible copy wins
    /// and a busted copy never becomes a call of its own.
    /// </summary>
    private bool Evaluate(string w)
    {
        w = w.Trim('?', '.', ',', '=', '+', '!');
        if (w.Length < 3 || w.Length > 15) return false;
        w = Unglue(w);
        if (!Shape(w)) return false;
        bool known = Known(w);
        if ((OnlyKnownNow?.Invoke() ?? OnlyKnown) && IsKnown != null && !known) return false;

        // older readings fade, so a new station on the same frequency can take over
        foreach (var k in _score.Keys.ToList()) { _score[k] *= 0.9; if (_score[k] < 0.1) _score.Remove(k); }
        _score[w] = ScoreOf(w) + 1 + (Introducers.Contains(_prevWord) ? 0.5 : 0);
        if (_score.Count > 40) foreach (var k in _score.OrderBy(kv => kv.Value).Take(10).Select(kv => kv.Key).ToList()) _score.Remove(k);

        // the winner: most votes, helped by MASTER.DTA and by the partial copies it contains
        string best = w; double bestRank = double.MinValue;
        foreach (var c in _score.Keys)
        {
            double r = Rank(c);
            if (r > bestRank + 1e-9 || (Math.Abs(r - bestRank) < 1e-9 && c.Length > best.Length)) { best = c; bestRank = r; }
        }
        double need = Math.Max(1.5, RepeatsRequired * 0.9);
        if (Callsign == null) Candidate = best;
        if (best == Callsign || !(bestRank >= need || Known(best))) return false;
        if (Callsign != null)
        {
            double cur = Rank(Callsign);
            bool related = Related(Callsign, best);
            bool upgrade = IsFragment(Callsign, best) || IsGlued(Callsign, best) || (Known(best) && !Known(Callsign));
            if (related && !upgrade && bestRank < cur + 0.8) return false;   // a near copy must clearly beat the current call
            if (!related && bestRank < cur + 0.5) return false;             // another station: wait until it dominates
        }
        PreviousCallsign = Callsign;
        Callsign = best;
        Candidate = null;
        return true;
    }
}
