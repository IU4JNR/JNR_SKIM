using System;
using System.Collections.Generic;
using System.Linq;

namespace SunSkim;

/// <summary>
/// Places station labels under a horizontal waterfall: each label wants to be centred on its frequency;
/// labels that would overlap go to the next row (up to <c>rows</c>), or are nudged sideways a little.
/// Higher priority labels (5NN, known callsign, stronger) are placed first.
/// </summary>
public static class LabelLayout
{
    public readonly record struct Item(float X, float Width, double Priority);
    public readonly record struct Place(int Row, float Left);

    /// <param name="preferred">Row each label had last time (-1 = new): a label keeps its row while it still fits there.</param>
    /// <param name="neverHide">When no row is free, put the label on the least crowded row instead of hiding it.</param>
    public static Place[] Assign(IReadOnlyList<Item> items, float areaWidth, int rows = 3, float gap = 6, float maxShift = 80,
                                 IReadOnlyList<int>? preferred = null, bool neverHide = false)
    {
        var result = new Place[items.Count];
        for (int i = 0; i < result.Length; i++) result[i] = new Place(-1, 0);
        rows = Math.Max(1, rows);
        var occupied = new List<(float a, float b)>[rows];
        for (int r = 0; r < rows; r++) occupied[r] = new List<(float, float)>();

        bool Free(int r, float a, float b) => occupied[r].All(o => b + gap <= o.a || a >= o.b + gap);
        int Pref(int i) => preferred != null && i < preferred.Count && preferred[i] >= 0 && preferred[i] < rows ? preferred[i] : -1;

        bool TryRow(int i, int r, float want, float w)
        {
            if (Free(r, want, want + w)) { occupied[r].Add((want, want + w)); result[i] = new Place(r, want); return true; }
            for (float s = 8; s <= maxShift; s += 8)
                foreach (float cand in new[] { want - s, want + s })
                {
                    if (cand < 0 || cand + w > areaWidth) continue;
                    if (Free(r, cand, cand + w)) { occupied[r].Add((cand, cand + w)); result[i] = new Place(r, cand); return true; }
                }
            return false;
        }

        // labels that already have a row go first (they keep it), then the new ones; higher priority first
        var order = Enumerable.Range(0, items.Count)
            .OrderByDescending(i => Pref(i) >= 0 ? 1 : 0).ThenByDescending(i => items[i].Priority).ToList();
        foreach (int i in order)
        {
            var it = items[i];
            float w = Math.Min(it.Width, areaWidth);
            float want = Math.Clamp(it.X - w / 2, 0, Math.Max(0, areaWidth - w));
            int pr = Pref(i);
            if (pr >= 0 && TryRow(i, pr, want, w)) continue;
            bool placed = false;
            // 1) exactly under the frequency, first free row
            for (int r = 0; r < rows && !placed; r++)
                if (Free(r, want, want + w)) { occupied[r].Add((want, want + w)); result[i] = new Place(r, want); placed = true; }
            // 2) nudged sideways, smallest shift first
            for (int r = 0; r < rows && !placed; r++) placed = TryRow(i, r, want, w);
            // 3) no room anywhere: the least crowded row, overlapping, rather than disappearing
            if (!placed && neverHide)
            {
                int best = 0; float bestOv = float.MaxValue;
                for (int r = 0; r < rows; r++)
                {
                    float ov = occupied[r].Sum(o => Math.Max(0, Math.Min(want + w, o.b) - Math.Max(want, o.a)));
                    if (ov < bestOv) { bestOv = ov; best = r; }
                }
                occupied[best].Add((want, want + w)); result[i] = new Place(best, want);
            }
        }
        return result;
    }
}
