using System;

struct Key : IComparable<Key>
{
    public int Value;
    public readonly int CompareTo(Key other) => Value < other.Value ? -1 : Value > other.Value ? 1 : 0;
}

static class Program
{
    static int Main()
    {
        string first = "/api/health";
        string second = "/api/items";
        if (first.AsBytes().SequenceCompareTo(other: second.AsBytes()) >= 0) return 1;

        ReadOnlySpan<int> prefix = [1, 7];
        ReadOnlySpan<int> extended = [1, 7, 9];
        if (prefix.SequenceCompareTo(extended) >= 0) return 2;

        Span<Key> left = stackalloc Key[] { new() { Value = 1 }, new() { Value = 7 } };
        ReadOnlySpan<Key> right = [new() { Value = 1 }, new() { Value = 9 }];
        return left.SequenceCompareTo(right) < 0 ? 0 : 3;
    }
}
