using System;
using System.Collections.Generic;

struct Row : IComparable<Row>, IEquatable<Row>
{
    public int Key;
    public int Tag;

    public readonly int CompareTo(Row other) =>
        Key < other.Key ? -1 : Key > other.Key ? 1 : 0;

    public readonly bool Equals(Row other) => Key == other.Key;
}

static class Program
{
    static int Main()
    {
        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 7, Tag = 70 },
            new() { Key = 1, Tag = 10 },
            new() { Key = 3, Tag = 30 }
        };
        rows.Sort();
        Row needle = new() { Key = 3 };
        if (rows.IndexOf(needle) != 1 || rows.BinarySearch(needle) != 1) return 1;

        ReadOnlySpan<Row> sameKeys = stackalloc Row[]
        {
            new() { Key = 1, Tag = 100 },
            new() { Key = 3, Tag = 300 },
            new() { Key = 7, Tag = 700 }
        };
        if (!rows.SequenceEqual(sameKeys) || rows.IndexOfAny(sameKeys[1..]) != 1) return 2;

        List<Row> list = new(8)
        {
            new() { Key = 1, Tag = 10 },
            new() { Key = 3, Tag = 30 },
            new() { Key = 3, Tag = 31 },
            new() { Key = 7, Tag = 70 }
        };
        if (!list.Contains(needle) || !list.Remove(needle)) return 3;
        return list.IndexOf(needle) == 1 && list[1].Tag == 31 && list.Count == 3 && list.Capacity == 8 ? 0 : 4;
    }
}
