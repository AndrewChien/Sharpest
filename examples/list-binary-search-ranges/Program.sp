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
        List<int> keys = new(8) { 99, 1, 3, 7, -99 };
        if (keys.BinarySearch(1, 3, 3, null) != 2) return 1;
        int missing = keys.BinarySearch(index: 1, count: 3, item: 5, comparer: default);
        if (missing >= 0 || ~missing != 3) return 2;
        if (keys.BinarySearch(keys.Count, 0, 5, null) != ~keys.Count) return 3;

        List<int> reversed = new(8) { 99, 9, 7, 3, -99 };
        Descending comparer = default;
        if (reversed.BinarySearch(1, 3, 7, comparer) != 2) return 4;
        if (reversed.BinarySearch(1, 3, 8, comparer) != ~2) return 5;
        return keys.Count == 5 && keys.Capacity == 8 && keys[0] == 99 && keys[4] == -99 ? 0 : 6;
    }
}
