using System;
using System.Collections.Generic;

readonly record struct Entry(int Id, bool Active);

static class Program
{
    static T LastMatching<T>(in List<T> values, Predicate<T> match) where T : unmanaged
        => values.FindLast(match);

    static int Main()
    {
        List<int> values = new(8) { 1, 2, 3, 4, 5, 6 };
        Predicate<int> even = static value => value % 2 == 0;
        int first = values.Find(even);
        int last = values.FindLast(match: even);
        int index = values.FindLastIndex(startIndex: 4, count: 3, match: even);

        List<Entry> entries = new() { new(1, false), new(7, true), new(9, true) };
        Entry active = LastMatching(in entries, static entry => entry.Active);
        Entry missing = entries.Find(static entry => entry.Id < 0);
        List<int> empty = new();

        return first == 2 && last == 6 && index == 3 &&
            values.FindLastIndex(even) == 5 && values.FindLastIndex(2, even) == 1 &&
            values.Count == 6 && values.Capacity == 8 && active.Id == 9 && missing.Id == 0 &&
            empty.FindLast(even) == 0 && empty.FindLastIndex(-1, 0, even) == -1 ? 0 : 1;
    }
}
