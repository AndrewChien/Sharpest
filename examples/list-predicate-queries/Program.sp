using System;
using System.Collections.Generic;

readonly record struct Entry(int Id, bool Active);

static class Program
{
    static int Locate<T>(in List<T> values, Predicate<T> match) where T : unmanaged
        => values.FindIndex(match);

    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static Predicate<int> Build(ref int trace)
    {
        trace = trace * 10 + 3;
        return static value => value == 7;
    }

    static int Main()
    {
        List<int> values = new(8) { 1, 7, 3, 7 };
        Predicate<int> seven = static value => value == 7;
        int trace = 0;
        int index = values.FindIndex(match: Build(ref trace),
            count: Mark(ref trace, 2), startIndex: Mark(ref trace, 1));
        ref readonly List<int> alias = ref values;
        bool found = values.Exists(seven);

        List<Entry> entries = new(6) { new(1, false), new(2, true), new(3, true) };
        int active = Locate(in entries, static entry => entry.Active);
        List<int> empty = new();

        return index == 1 && trace == 321 && found && alias.Count == 4 &&
            values.FindIndex(2, seven) == 3 && values.FindIndex(2, 1, seven) == -1 &&
            values.TrueForAll(static value => value > 0) && values.Capacity == 8 &&
            active == 1 && entries.TrueForAll(static entry => entry.Id > 0) &&
            empty.FindIndex(seven) == -1 && !empty.Exists(seven) &&
            empty.TrueForAll(static value => false) ? 0 : 1;
    }
}
