using System;
using Arrays = System.Array;

struct Row : IComparable<Row>
{
    public int Key;
    public readonly int CompareTo(Row other) => Key < other.Key ? -1 : Key > other.Key ? 1 : 0;
}

static class Program
{
    static int Find<T>(in T[] values, T value) where T : unmanaged, IComparable<T>
    {
        return Array.BinarySearch(values, value);
    }

    static int Main()
    {
        int[] values = { 99, 1, 3, 7, -99 };
        int found = Arrays.BinarySearch(values, index: 1, length: 3, value: 3);
        int missing = Array.BinarySearch(value: 5, array: values, index: 1, length: 3);
        if (found != 2 || missing >= 0 || ~missing != 3) return 1;

        ref readonly int[] read = ref values;
        if (Array.BinarySearch(read, 1, 3, 7) != 3) return 2;
        if (Array.BinarySearch(values, values.Length, 0, 7) != ~values.Length) return 3;

        Row[] rows = { new() { Key = 1 }, new() { Key = 3 }, new() { Key = 7 } };
        return Find(in rows, new Row { Key = 5 }) == ~2 ? 0 : 4;
    }
}
