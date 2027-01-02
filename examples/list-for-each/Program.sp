using System;
using System.Collections.Generic;

struct Row
{
    public int Key;
}

static class Program
{
    static void Check(int value)
    {
        int check = 7 / value;
    }

    static void Each<T>(in List<T> values, Action<T> action) where T : unmanaged
    {
        values.ForEach(action);
    }

    static int Main()
    {
        List<int> values = new(16) { 1, 3, 7, 0 };
        values.RemoveAt(3);
        values.ForEach(action: Check);
        if (values.Count != 3 || values.Capacity != 16) return 1;

        List<Row> rows = new() { new() { Key = 7 } };
        rows.ForEach(static item => item.Key++);
        if (rows[0].Key != 7) return 2;

        List<short> small = new() { 1, 7 };
        Each(in small, static item => { int check = 7 / item; });

        List<Func<int>> readers = new() { static () => 1, static () => 7 };
        readers.ForEach(static read => { int check = 7 / read(); });

        values.Clear();
        values.ForEach(static item => { int fail = 1 / item; });
        values.Add(7);
        List<int> moved = values;
        return moved.Count == 1 && moved.Capacity == 16 && moved[0] == 7 ? 0 : 3;
    }
}
