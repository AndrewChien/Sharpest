using System;

readonly record struct Row(int Key);

static class Program
{
    static void SetAll<T>(ref T[] values, T value) where T : unmanaged
    {
        Array.Fill(values, value);
    }

    static int Main()
    {
        int[] values = { 99, 1, 3, 5, -99 };
        Array.Fill(values, 7, startIndex: 1, count: 3);
        if (values[0] != 99 || values[1] != 7 || values[2] != 7 || values[3] != 7 || values[4] != -99) return 1;
        Array.Fill(values, values[1], startIndex: values.Length, count: 0);

        Row[] rows = { new(1), new(3) };
        SetAll(ref rows, new Row(7));
        if (rows[0].Key != 7 || rows[1].Key != 7) return 2;

        bool?[] flags = { true, false };
        Array.Fill<bool?>(flags, null);
        return !flags[0].HasValue && !flags[1].HasValue ? 0 : 3;
    }
}
