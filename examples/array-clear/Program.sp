using System;

readonly record struct Row(bool? Flag, int Key);

static class Program
{
    static void Reset<T>(ref T[] values) where T : unmanaged
    {
        Array.Clear(values);
    }

    static int Main()
    {
        int[] values = { 99, 1, 3, 7, -99 };
        Array.Clear(values, index: 1, length: 3);
        if (values[0] != 99 || values[1] != 0 || values[2] != 0 || values[3] != 0 || values[4] != -99) return 1;
        Array.Clear(values, values.Length, 0);
        Reset(ref values);
        if (values[0] != 0 || values[4] != 0) return 2;

        Row[] rows = { new(true, 7), new(false, 9) };
        Array.Clear(rows);
        if (rows[0].Flag.HasValue || rows[1].Flag.HasValue || rows[0].Key != 0 || rows[1].Key != 0) return 3;

        Func<int>?[] callbacks = { static () => 7, null };
        Array.Clear(callbacks);
        return callbacks[0] is null && callbacks[1] is null ? 0 : 4;
    }
}
