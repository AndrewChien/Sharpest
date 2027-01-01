using System;
using System.Collections.Generic;

readonly record struct Entry(int Id, bool Active);

static class Program
{
    static List<T> Select<T>(in List<T> values, Predicate<T> match) where T : unmanaged
        => values.FindAll(match);

    static int Main()
    {
        List<int> values = new(8) { 1, 2, 3, 4 };
        Predicate<int> even = static value => value % 2 == 0;
        List<int> selected = Select(in values, even);
        values.Clear();

        List<Entry> entries = new(6) { new(1, false), new(7, true), new(9, false) };
        List<Entry> active = entries.FindAll(match: static entry => entry.Active);
        List<Entry> missing = entries.FindAll(static entry => entry.Id < 0);
        entries.Clear();

        return selected.Count == 2 && selected[0] == 2 && selected[1] == 4 &&
            values.Count == 0 && values.Capacity == 8 && active.Count == 1 && active[0].Id == 7 &&
            missing.Count == 0 && missing.Capacity == 0 && entries.Capacity == 6 ? 0 : 1;
    }
}
