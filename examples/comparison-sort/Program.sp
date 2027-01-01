using System;
using System.Collections.Generic;

struct Row
{
    public int Key;
    public int Tag;
}

static class Program
{
    static int Compare(Row x, Row y)
    {
        if (x.Key != y.Key) return x.Key > y.Key ? -1 : 1;
        return x.Tag < y.Tag ? -1 : x.Tag > y.Tag ? 1 : 0;
    }

    static int Main()
    {
        Comparison<Row> order = Compare;
        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 1, Tag = 11 },
            new() { Key = 3, Tag = 33 },
            new() { Key = 3, Tag = 22 }
        };
        rows.Sort(comparison: order);
        if (rows[0].Tag != 22 || rows[1].Tag != 33 || rows[2].Tag != 11) return 1;

        List<Row> list = new(8)
        {
            new() { Key = 1, Tag = 11 },
            new() { Key = 3, Tag = 33 }
        };
        list.Sort(order);
        if (list[0].Key != 3 || list[1].Key != 1 || list.Capacity != 8) return 2;

        Span<bool> flags = stackalloc bool[] { false, true, false };
        flags.Sort(static (x, y) => x == y ? 0 : x ? -1 : 1);
        return flags[0] && !flags[1] && !flags[2] ? 0 : 3;
    }
}
