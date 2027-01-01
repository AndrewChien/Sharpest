using System;

struct Row : IEquatable<Row>
{
    public int Key, Tag;
    public readonly bool Equals(Row other) => Key == other.Key;
}

static class Program
{
    static int FindLast<T>(in T[] values, T needle) where T : unmanaged, IEquatable<T>
    {
        return Array.LastIndexOf(values, needle);
    }

    static int Main()
    {
        int[] values = { 7, 1, 7, 3, 7 };
        if (Array.IndexOf(values, 7, startIndex: 1, count: 3) != 2) return 1;
        if (Array.LastIndexOf(value: 7, array: values, startIndex: 3, count: 3) != 2) return 2;
        if (Array.IndexOf(values, 7, values.Length, 0) != -1) return 3;

        int[] empty = Array.Empty<int>();
        if (Array.LastIndexOf(empty, 7, -1, 0) != -1 || Array.LastIndexOf(empty, 7, 0, 0) != -1) return 4;

        Row[] rows = { new() { Key = 7, Tag = 10 }, new() { Key = 1, Tag = 20 }, new() { Key = 7, Tag = 30 } };
        return FindLast(in rows, new Row { Key = 7 }) == 2 && rows[2].Tag == 30 ? 0 : 5;
    }
}
