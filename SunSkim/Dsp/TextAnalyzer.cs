using System;
using System.Collections.Generic;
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
    private readonly Dictionary<string, int> _counts = new();

    public string? Callsign { get; private set; }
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

    private bool Evaluate(string w)
    {
        w = w.Trim('?', '.', ',', '=', '+', '!');
        if (w.Length < 3 || w.Length > 13 || NotCalls.Contains(w)) return false;
        if (!CallRx.IsMatch(w)) return false;
        _counts.TryGetValue(w, out int n);
        n++;
        _counts[w] = n;
        if (_counts.Count > 30) _counts.Clear();
        bool known = IsKnown?.Invoke(w) ?? false;
        if ((OnlyKnownNow?.Invoke() ?? OnlyKnown) && IsKnown != null && !known) return false;
        bool confirmed = known || n >= RepeatsRequired || Introducers.Contains(_prevWord);
        if (confirmed && w != Callsign)
        {
            Callsign = w;
            return true;
        }
        return false;
    }
}
