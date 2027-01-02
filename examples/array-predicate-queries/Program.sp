using System;

readonly record struct Row(int Key, bool Active);

static class Program
{
    static int Locate<T>(in T[] values, Predicate<T> match) where T : unmanaged
    {
        return Array.FindLastIndex(values, match);
    }

    static int Main()
    {
        int[] values = { 1, 7, 3, 7 };
        if (!Array.Exists(values, static item => item == 7)) return 1;
        if (!Array.TrueForAll(values, static item => item > 0)) return 2;
        if (Array.FindIndex(values, 2, 2, static item => item == 7) != 3) return 3;
        if (Array.FindLastIndex(values, 2, 2, static item => item == 7) != 1) return 4;
        if (Locate(in values, static item => item == 7) != 3) return 5;

        Row[] rows = { new(1, true), new(7, false), new(9, true) };
        Row first = Array.Find(rows, static item => item.Active);
        Row last = Array.FindLast(rows, static item => item.Active);
        Row missing = Array.Find(rows, static item => item.Key == 100);
        if (first.Key != 1 || last.Key != 9 || missing.Key != 0 || missing.Active) return 6;

        bool?[] flags = { true, false };
        if (Array.Find(flags, static item => false) is not null) return 7;
        int[] empty = Array.Empty<int>();
        if (Array.Exists(empty, static item => true) || !Array.TrueForAll(empty, static item => false)) return 8;
        if (Array.FindLastIndex(empty, -1, 0, static item => true) != -1) return 9;

        values[0] = 7;
        return Array.FindIndex(values, static item => item == 7) == 0 ? 0 : 10;
    }
}
