using System;

class Entry
{
    public int Key;
}

readonly record struct Row(int Key, bool Active);

static class Program
{
    static U[] Map<T, U>(in T[] values, Converter<T, U> converter) where T : unmanaged
    {
        return Array.ConvertAll(values, converter);
    }

    static int Main()
    {
        int[] values = { 1, 3, 7 };
        Entry[] entries = Array.ConvertAll(values, static item => new Entry { Key = item });
        values[0] = 99;
        if (entries.Length != 3 || entries[0].Key != 1 || entries[2].Key != 7) return 1;

        Row[] rows = Array.ConvertAll(values, static item => new Row(item, item > 3));
        if (rows[1].Key != 3 || rows[1].Active || !rows[2].Active) return 2;

        short[] small = { 1, 7 };
        Converter<short, Entry> create = static item => new Entry { Key = item };
        Entry[] generic = Map(in small, create);
        if (generic[1].Key != 7) return 3;

        bool?[] flags = Array.ConvertAll<int, bool?>(values, static item => item == 3 ? (bool?)null : true);
        if (flags[1] is not null || flags[2] != true) return 4;

        int[][] nested = Array.ConvertAll(small, static item => new int[] { item });
        return nested.Length == 2 && nested[1][0] == 7 ? 0 : 5;
    }
}
