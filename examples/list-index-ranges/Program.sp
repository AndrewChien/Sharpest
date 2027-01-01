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
        List<Row> rows = new(8)
        {
            new() { Key = 7, Tag = 10 },
            new() { Key = 1, Tag = 20 },
            new() { Key = 7, Tag = 30 },
            new() { Key = 3, Tag = 40 },
            new() { Key = 7, Tag = 50 }
        };
        Row needle = new() { Key = 7, Tag = 99 };
        if (rows.IndexOf(needle, 1) != 2) return 1;
        if (rows.IndexOf(item: needle, index: 3, count: 2) != 4) return 2;
        if (rows.IndexOf(needle, 1, 1) != -1) return 3;
        if (rows.IndexOf(needle, rows.Count, 0) != -1) return 4;
        if (rows.LastIndexOf(needle, 3, 3) != 2) return 5;
        return rows.Count == 5 && rows.Capacity == 8 && rows[2].Tag == 30 ? 0 : 6;
    }
}
