public readonly record struct FieldRange(int Start, int Length, bool Quoted, bool Escaped)
{
    public int End() => Start + Length;
}

static class Program
{
    static int Main()
    {
        FieldRange original = new(3, 4, true, false);
        FieldRange updated = original with { Length = 7, Escaped = true };
        int start, length;
        bool quoted, escaped;
        updated.Deconstruct(out start, out length, out quoted, out escaped);
        if (start != 3 || length != 7 || !quoted || !escaped) return 1;
        if (original.End() != 7 || updated.End() != 10) return 2;
        FieldRange expected = new(3, 7, true, true);
        if (updated != expected || !updated.Equals(expected)) return 3;
        if (updated.GetHashCode() != expected.GetHashCode()) return 4;
        return 0;
    }
}
