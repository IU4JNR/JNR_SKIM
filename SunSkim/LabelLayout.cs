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

    public static Place[] Assign(IReadOnlyList<Item> items, float areaWidth, int rows = 3, float gap = 6, float maxShift = 80)
    {
        var result = new Place[items.Count];
        for (int i = 0; i < result.Length; i++) result[i] = new Place(-1, 0);
        rows = Math.Max(1, rows);
        var occupied = new List<(float a, float b)>[rows];
        for (int r = 0; r < rows; r++) occupied[r] = new List<(float, float)>();

        bool Free(int r, float a, float b) => occupied[r].All(o => b + gap <= o.a || a >= o.b + gap);

        foreach (int i in Enumerable.Range(0, items.Count).OrderByDescending(i => items[i].Priority))
        {
            var it = items[i];
            float w = Math.Min(it.Width, areaWidth);
            float want = Math.Clamp(it.X - w / 2, 0, Math.Max(0, areaWidth - w));
            bool placed = false;
            // 1) exactly under the frequency, first free row
            for (int r = 0; r < rows && !placed; r++)
                if (Free(r, want, want + w)) { occupied[r].Add((want, want + w)); result[i] = new Place(r, want); placed = true; }
            // 2) nudged sideways, smallest shift first
            for (float s = 8; s <= maxShift && !placed; s += 8)
                foreach (float cand in new[] { want - s, want + s })
                {
                    if (placed) break;
                    if (cand < 0 || cand + w > areaWidth) continue;
                    for (int r = 0; r < rows && !placed; r++)
                        if (Free(r, cand, cand + w)) { occupied[r].Add((cand, cand + w)); result[i] = new Place(r, cand); placed = true; }
                }
        }
        return result;
    }
}
