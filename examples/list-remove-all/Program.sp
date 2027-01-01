using System;
using System.Collections.Generic;

readonly record struct Entry(int Id, bool Discard);

static class Program
{
    static int DropMatching<T>(ref List<T> values, Predicate<T> match) where T : unmanaged
        => values.RemoveAll(match);

    static int Main()
    {
        List<int> pending = new(8) { 1, 2, 3, 4 };
        Predicate<int> even = static value => value % 2 == 0;
        int removed = DropMatching(ref pending, even);

        List<Entry> entries = new(6) { new(1, false), new(2, true), new(3, false) };
        int discarded = entries.RemoveAll(match: static entry => entry.Discard);

        return removed == 2 && pending.Count == 2 && pending.Capacity == 8 &&
            pending[0] == 1 && pending[1] == 3 && even(obj: 4) &&
            discarded == 1 && entries.Count == 2 && entries.Capacity == 6 &&
            entries[0].Id == 1 && entries[1].Id == 3 ? 0 : 1;
    }
}
