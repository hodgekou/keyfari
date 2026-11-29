// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>
/// Picks out, from the outlines found in a screenshot, the ones that are probably icon buttons.
/// There is no model behind this, only geometry: an icon is a small, roughly square shape that
/// sits in a row or a column of others like it, as in a toolbar. That misses lone icons and
/// lets through decoration that happens to line up.
/// </summary>
public static class IconCandidates
{
    public sealed record Limits
    {
        /// <summary>
        /// Parts of one icon, such as a speaker and its waves, lie at most this far apart.
        /// Letters of a word do too, which joins them into something too wide to be an icon.
        /// </summary>
        public double MergeGap { get; init; } = 5;
        public double MinimumSide { get; init; } = 8;
        public double MaximumSide { get; init; } = 44;
        /// <summary>The longer side is at most this many times the shorter one.</summary>
        public double MaximumAspect { get; init; } = 2;
        /// <summary>Icons of one row have their middles within this distance across the row.</summary>
        public double Alignment { get; init; } = 6;
        /// <summary>Neighbours in a row are at most this many icon sizes apart.</summary>
        public double MaximumSpacing { get; init; } = 4;
        /// <summary>A row or column needs this many icons to count.</summary>
        public int MinimumRun { get; init; } = 3;
        public int MaximumCount { get; init; } = 80;
    }

    /// <summary>The frames worth a label, in reading order.</summary>
    /// <param name="outlines">Bounding boxes of the outlines found in the screenshot, in any order.</param>
    /// <param name="occupied">Frames that already carry a label or hold text; nothing inside or over them is an icon of its own.</param>
    /// <param name="limits">The sizes and spacings that make an icon.</param>
    public static IReadOnlyList<Rect> Find(IReadOnlyList<Rect> outlines, IReadOnlyList<Rect> occupied, Limits? limits = null)
    {
        limits ??= new Limits();
        var merged = Merge(outlines.Where(box => box.Width <= limits.MaximumSide && box.Height <= limits.MaximumSide).ToList(), limits.MergeGap);
        var sized = merged.Where(box =>
        {
            var shortSide = Math.Min(box.Width, box.Height);
            var longSide = Math.Max(box.Width, box.Height);
            return shortSide >= limits.MinimumSide && longSide <= limits.MaximumSide && longSide <= shortSide * limits.MaximumAspect;
        });
        var free = sized.Where(box =>
        {
            var middle = box.Center;
            return !occupied.Any(frame => frame.Contains(middle) || frame.Intersects(box.Inset(1, 1)));
        }).ToList();

        var rows = free.Select((_, index) => RunLength(index, free, horizontal: true, limits)).ToList();
        var columns = free.Select((_, index) => RunLength(index, free, horizontal: false, limits)).ToList();

        // A sidebar often keeps a pair of icons at its far end, such as WeChat's phone and menu
        // below its tabs. Too few to count alone, they count when they continue a full run.
        bool ContinuesRun(int index, bool horizontal)
        {
            var runs = horizontal ? rows : columns;
            return runs[index] >= 2
                && Enumerable.Range(0, free.Count).Any(other =>
                    runs[other] >= limits.MinimumRun && InLine(free[index], free[other], horizontal, limits));
        }

        return Enumerable.Range(0, free.Count)
            .Where(index =>
                rows[index] >= limits.MinimumRun || columns[index] >= limits.MinimumRun
                || ContinuesRun(index, horizontal: true) || ContinuesRun(index, horizontal: false))
            .Select(index => free[index])
            .OrderBy(box => (int)Math.Floor(box.MidY / 12))
            .ThenBy(box => box.MidX)
            .Take(limits.MaximumCount)
            .ToList();
    }

    /// <summary>
    /// Joins boxes that touch or lie within <paramref name="gap"/> of each other, until none do.
    /// </summary>
    internal static List<Rect> Merge(List<Rect> boxes, double gap)
    {
        var result = boxes;
        var changed = true;
        while (changed)
        {
            changed = false;
            var next = new List<Rect>();
            foreach (var box in result)
            {
                var index = next.FindIndex(other => other.Inset(-gap, -gap).Intersects(box));
                if (index >= 0)
                {
                    next[index] = next[index].Union(box);
                    changed = true;
                }
                else
                {
                    next.Add(box);
                }
            }
            result = next;
        }
        return result;
    }

    /// <summary>Whether two boxes sit on one row or column and are of a like size.</summary>
    private static bool InLine(Rect box, Rect other, bool horizontal, Limits limits)
    {
        var across = horizontal ? Math.Abs(box.MidY - other.MidY) : Math.Abs(box.MidX - other.MidX);
        var size = Math.Max(box.Width, box.Height);
        var otherSize = Math.Max(other.Width, other.Height);
        return across <= limits.Alignment && otherSize <= size * 1.8 && size <= otherSize * 1.8;
    }

    /// <summary>How many boxes, the one at <paramref name="index"/> included, line up with it along a row or a column without a wide gap.</summary>
    private static int RunLength(int index, List<Rect> boxes, bool horizontal, Limits limits)
    {
        var box = boxes[index];
        double Along(Rect rect) => horizontal ? rect.MidX : rect.MidY;
        var size = Math.Max(box.Width, box.Height);

        // The ones in line with it and of a like size, ordered along the line.
        var line = boxes.Where(other => InLine(box, other, horizontal, limits)).OrderBy(Along).ToList();
        var position = line.IndexOf(box);
        if (position < 0) return 1;

        // Walk outward in both directions for as long as the neighbours stay close.
        var count = 1;
        var previous = box;
        for (var i = position + 1; i < line.Count; i++)
        {
            if (Along(line[i]) - Along(previous) > size * limits.MaximumSpacing) break;
            count++;
            previous = line[i];
        }
        previous = box;
        for (var i = position - 1; i >= 0; i--)
        {
            if (Along(previous) - Along(line[i]) > size * limits.MaximumSpacing) break;
            count++;
            previous = line[i];
        }
        return count;
    }
}
