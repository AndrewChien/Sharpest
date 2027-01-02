using System;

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

    static void Each<T>(in T[] values, Action<T> action) where T : unmanaged
    {
        Array.ForEach(values, action);
    }

    static Action<int> Build(ref int trace)
    {
        trace = trace * 10 + 2;
        return Check;
    }

    static ref int[] Source(ref int[] values, ref int trace)
    {
        trace = trace * 10 + 1;
        return ref values;
    }

    static int Main()
    {
        int[] values = { 1, 3, 7 };
        int trace = 0;
        Array.ForEach(action: Build(ref trace), array: Source(ref values, ref trace));
        if (trace != 21) return 1;

        Row[] rows = { new() { Key = 7 } };
        Array.ForEach(rows, static item => item.Key++);
        if (rows[0].Key != 7) return 2;

        short[] small = { 1, 7 };
        Each(in small, static item => { int check = 7 / item; });

        Func<int>[] readers = { static () => 1, static () => 7 };
        Array.ForEach(readers, static read => { int check = 7 / read(); });

        int[] empty = Array.Empty<int>();
        Array.ForEach(empty, static item => { int fail = 1 / item; });

        values[0] = 9;
        int[] moved = values;
        return moved[0] == 9 && small[1] == 7 ? 0 : 3;
    }
}
