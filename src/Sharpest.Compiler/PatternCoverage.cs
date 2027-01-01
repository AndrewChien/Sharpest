namespace Sharpest.Compiler;

// Rectangles over scalar leaves. Unknown shapes never prove coverage.
internal sealed class PatternCoverage(ScalarPatternRange[] domain)
{
    internal const int MaximumBoxes = 256;
    private IReadOnlyList<ScalarPatternRange[]> remaining = [domain];
    public bool Exhaustive => remaining.Count == 0;

    public bool Add(IReadOnlyList<ScalarPatternRange[]>? matches, bool unconditional)
    {
        var reachable = matches is null ? !Exhaustive : remaining.Any(left => matches.Any(right => Intersects(left, right)));
        if (unconditional && matches is not null) remaining = Except(remaining, matches) ?? [domain];
        return reachable;
    }

    public static bool Intersects(ScalarPatternRange[] left, ScalarPatternRange[] right)
    {
        for (var i = 0; i < left.Length; i++)
            if (left[i].Min > right[i].Max || left[i].Max < right[i].Min) return false;
        return true;
    }

    public static IReadOnlyList<ScalarPatternRange[]>? Except(IReadOnlyList<ScalarPatternRange[]> source,
        IReadOnlyList<ScalarPatternRange[]> excluded)
    {
        var result = source;
        foreach (var cut in excluded)
        {
            var next = new List<ScalarPatternRange[]>();
            foreach (var box in result)
            {
                if (!Intersects(box, cut)) next.Add(box);
                else
                {
                    var middle = (ScalarPatternRange[])box.Clone();
                    for (var i = 0; i < box.Length; i++)
                    {
                        var low = Int128.Max(middle[i].Min, cut[i].Min);
                        var high = Int128.Min(middle[i].Max, cut[i].Max);
                        if (middle[i].Min < low)
                        {
                            var piece = (ScalarPatternRange[])middle.Clone();
                            piece[i] = new(middle[i].Min, low - 1);
                            next.Add(piece);
                        }
                        if (middle[i].Max > high)
                        {
                            var piece = (ScalarPatternRange[])middle.Clone();
                            piece[i] = new(high + 1, middle[i].Max);
                            next.Add(piece);
                        }
                        middle[i] = new(low, high);
                    }
                }
                if (next.Count > MaximumBoxes) return null;
            }
            result = next;
        }
        return result;
    }
}
