using System;
using System.Collections.Generic;

struct Descending : IComparer<int>
{
    public readonly int Compare(int x, int y) => x > y ? -1 : x < y ? 1 : 0;
}

static class Program
{
    static int Main()
    {
        List<int> keys = new(8) { 99, 7, 1, 3, -99 };
        keys.Sort(index: 1, count: 3, comparer: null);
        if (keys[0] != 99 || keys[1] != 1 || keys[2] != 3 || keys[3] != 7 || keys[4] != -99) return 1;
        if (keys.BinarySearch(1, 3, 3, null) != 2) return 2;

        Descending comparer = default;
        keys.Sort(1, 3, comparer);
        if (keys[1] != 7 || keys[2] != 3 || keys[3] != 1) return 3;
        if (keys.BinarySearch(1, 3, 5, comparer) != ~2) return 4;
        keys.Sort(keys.Count, 0, default);
        return keys.Count == 5 && keys.Capacity == 8 && keys[0] == 99 && keys[4] == -99 ? 0 : 5;
    }
}
