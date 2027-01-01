using System;
using System.Collections.Generic;

struct Row : IEquatable<Row>
{
    public int Key, Tag;
    public readonly bool Equals(Row other) => Key == other.Key;
}

static class Program
{
    static int Main()
    {
        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 7, Tag = 10 },
            new() { Key = 1, Tag = 20 },
            new() { Key = 7, Tag = 30 },
            new() { Key = 3, Tag = 40 }
        };
        Row needle = new() { Key = 7, Tag = 99 };
        ReadOnlySpan<Row> slice = rows[1..];
        if (!slice.Contains(needle) || slice.LastIndexOf(needle) != 1) return 1;
        if (rows.IndexOf(needle) != 0 || rows.LastIndexOf(needle) != 2) return 2;

        List<Row> list = new(8) { rows[0], rows[1], rows[2], rows[3] };
        if (list.LastIndexOf(needle) != 2 || list.LastIndexOf(needle, 1) != 0) return 3;
        if (list.LastIndexOf(item: needle, index: 3, count: 2) != 2) return 4;
        if (list.LastIndexOf(needle, 1, 1) != -1) return 5;
        return list.Count == 4 && list.Capacity == 8 && rows[2].Tag == 30 ? 0 : 6;
    }
}
