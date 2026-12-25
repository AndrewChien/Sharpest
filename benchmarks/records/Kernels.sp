public readonly record struct FieldRange(int Start, int Length, bool Quoted, bool Escaped);

static class RecordKernels
{
    public static int Step(int start, int length, int flags, int delta)
    {
        FieldRange original = new(start, length, (flags & 1) != 0, (flags & 2) != 0);
        FieldRange updated = original with { Start = original.Start + delta, Escaped = !original.Escaped };
        int first, count;
        bool quoted, escaped;
        updated.Deconstruct(out first, out count, out quoted, out escaped);
        return (first ^ count) + (quoted ? 17 : 0) + (escaped ? 31 : 0);
    }

    public static int Equal(int start, int length, int flags, int otherStart, int otherLength, int otherFlags)
    {
        FieldRange first = new(start, length, (flags & 1) != 0, (flags & 2) != 0);
        FieldRange second = new(otherStart, otherLength, (otherFlags & 1) != 0, (otherFlags & 2) != 0);
        return first == second ? 7 : 11;
    }
}
