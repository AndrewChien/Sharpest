using System;
using Arrays = System.Array;

struct Row : IComparable<Row>
{
    public int Key;
    public int Tag;
    public readonly int CompareTo(Row other) => Key < other.Key ? -1 : Key > other.Key ? 1 : 0;
}

static class Program
{
    static void Order<T>(ref T[] values) where T : unmanaged, IComparable<T>
    {
        Array.Sort(values);
    }

    static int Main()
    {
        int[] values = { 99, 7, 1, 3, 88 };
        Arrays.Sort(length: 3, array: values, index: 1);
        if (values[0] != 99 || values[1] != 1 || values[2] != 3 || values[3] != 7 || values[4] != 88) return 1;

        Array.Sort(values, static (x, y) => x < y ? 1 : x > y ? -1 : 0);
        if (values[0] != 99 || values[1] != 88 || values[4] != 1) return 2;

        Row[] rows = { new() { Key = 7, Tag = 70 }, new() { Key = 1, Tag = 10 } };
        Order(ref rows);
        return rows[0].Tag == 10 && rows[1].Tag == 70 ? 0 : 3;
    }
}
