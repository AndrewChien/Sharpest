using System;
using System.Collections.Generic;

struct Row : IComparable<Row>
{
    public int Key;
    public int Tag;

    public readonly int CompareTo(Row other) =>
        Key < other.Key ? -1 : Key > other.Key ? 1 : 0;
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
        ReadOnlySpan<Row> read = rows;
        int found = read.BinarySearch(comparable: new Row { Key = 3 });
        if (found != 1 || rows[found].Tag != 30) return 1;

        List<Row> list = new(8)
        {
            new() { Key = 7, Tag = 70 },
            new() { Key = 1, Tag = 10 },
            new() { Key = 3, Tag = 30 }
        };
        list.Sort();
        int missing = list.BinarySearch(item: new Row { Key = 5 });
        return missing == ~2 && list[0].Tag == 10 && list.Count == 3 && list.Capacity == 8 ? 0 : 2;
    }
}
