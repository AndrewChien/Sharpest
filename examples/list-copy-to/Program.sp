using System.Collections.Generic;

readonly record struct Entry(int Id, bool Active);

static class Program
{
    static void Transfer<T>(in List<T> values, ref T[] buffer) where T : unmanaged
        => values.CopyTo(buffer);

    static int Main()
    {
        List<int> values = new(8) { 1, 2, 7, 9 };
        int[] buffer = { -1, -1, -1, -1, -1, -1 };
        values.CopyTo(array: buffer, arrayIndex: 1);
        bool sentinels = buffer[0] == -1 && buffer[5] == -1;
        values.CopyTo(count: 2, array: buffer, index: 1, arrayIndex: 0);
        values.Clear();

        List<Entry> entries = new(6) { new(1, false), new(7, true) };
        Entry[] copied = new Entry[2];
        Transfer(in entries, ref copied);
        entries.Clear();

        List<int> empty = new();
        int[] none = new int[0];
        empty.CopyTo(none);
        empty.CopyTo(0, none, 0, 0);

        return sentinels && values.Count == 0 && values.Capacity == 8 &&
            buffer[0] == 2 && buffer[1] == 7 && buffer[2] == 2 && buffer[3] == 7 && buffer[4] == 9 &&
            copied[0].Id == 1 && !copied[0].Active && copied[1].Id == 7 && copied[1].Active &&
            entries.Count == 0 && entries.Capacity == 6 && none.Length == 0 ? 0 : 1;
    }
}
