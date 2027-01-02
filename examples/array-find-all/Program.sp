using System;

readonly record struct Row(int Key, bool Active);

static class Program
{
    static T[] Select<T>(in T[] values, Predicate<T> match) where T : unmanaged
    {
        return Array.FindAll(values, match);
    }

    static int Main()
    {
        int[] values = { 1, 2, 3, 4, 5, 6 };
        int[] evens = Array.FindAll(values, static item => item % 2 == 0);
        if (evens.Length != 3 || evens[0] != 2 || evens[1] != 4 || evens[2] != 6) return 1;
        values[1] = 99;
        if (evens[0] != 2) return 2;

        Row[] rows = { new(1, false), new(7, true), new(9, true) };
        Row[] active = Array.FindAll(rows, static item => item.Active);
        if (active.Length != 2 || active[0].Key != 7 || active[1].Key != 9) return 3;

        short[] small = { 1, 7, 9 };
        short[] seven = Select(in small, static item => item == 7);
        if (seven.Length != 1 || seven[0] != 7) return 4;

        Predicate<int>[] callbacks = { static item => true, static item => false };
        Predicate<int>[] accepted = Array.FindAll(callbacks, static callback => callback(7));
        if (accepted.Length != 1 || !accepted[0](7)) return 5;

        int[] empty = Array.FindAll(values, static item => false);
        return empty.Length == 0 ? 0 : 6;
    }
}
