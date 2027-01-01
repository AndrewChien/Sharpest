using System;
using System.Collections.Generic;

struct Row
{
    public int Key;
    public int Tag;
}

struct RowOrder : IComparer<Row>
{
    public readonly int Compare(Row x, Row y) => CompareKeys(x, y);

    public static int CompareKeys(Row x, Row y) => x.Key > y.Key ? -1 : x.Key < y.Key ? 1 : 0;
}

static class Program
{
    static int Main()
    {
        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 3, Tag = 30 },
            new() { Key = 9, Tag = 90 },
            new() { Key = 7, Tag = 70 }
        };
        rows.Sort(RowOrder.CompareKeys);
        RowOrder order = default;
        int found = rows.BinarySearch(value: new Row { Key = 7 }, comparer: order);
        if (found != 1 || rows[found].Tag != 70) return 1;

        ReadOnlySpan<Row> tail = rows[1..];
        int missing = tail.BinarySearch(new Row { Key = 5 }, order);
        if (missing != ~1) return 2;

        List<Row> list = new(8)
        {
            new() { Key = 9, Tag = 90 },
            new() { Key = 7, Tag = 70 },
            new() { Key = 3, Tag = 30 }
        };
        return list.BinarySearch(comparer: order, item: new Row { Key = 3 }) == 2 && list.Capacity == 8 ? 0 : 3;
    }
}
