using System;
using System.Collections.Generic;

struct Row
{
    public int Key;
    public int Tag;
}

struct RowOrder : IComparer<Row>
{
    public bool Descending;

    public readonly int Compare(Row x, Row y)
    {
        if (x.Key == y.Key) return 0;
        return (x.Key > y.Key) == Descending ? -1 : 1;
    }
}

static class Program
{
    static int Main()
    {
        RowOrder order = new() { Descending = true };
        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 3, Tag = 30 },
            new() { Key = 9, Tag = 90 },
            new() { Key = 7, Tag = 70 }
        };
        rows.Sort(comparer: order);
        int found = rows.BinarySearch(value: new Row { Key = 7 }, comparer: order);
        if (found != 1 || rows[found].Tag != 70) return 1;

        List<Row> list = new(8)
        {
            new() { Key = 3, Tag = 30 },
            new() { Key = 9, Tag = 90 },
            new() { Key = 7, Tag = 70 }
        };
        list.Sort(order);
        int missing = list.BinarySearch(new Row { Key = 5 }, order);
        return missing == ~2 && list.Count == 3 && list.Capacity == 8 ? 0 : 2;
    }
}
