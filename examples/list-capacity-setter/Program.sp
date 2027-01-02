using System.Collections.Generic;

class Entry
{
    public int Key;
}

static class Program
{
    static void SetCapacity<T>(ref List<T> values, int capacity) => values.Capacity = capacity;

    static int Main()
    {
        List<Entry> values = new(16) { new() { Key = 1 }, new() { Key = 7 } };
        SetCapacity(ref values, values.Count);
        if (values.Capacity != 2 || values[1].Key != 7) return 1;

        int previous = values.Capacity++;
        if (previous != 2 || values.Capacity != 3 || values.Count != 2) return 2;
        values.Capacity += values.Count;
        if (values.Capacity != 5 || values[0].Key != 1) return 3;

        values.Clear();
        values.Capacity = 0;
        if (values.Count != 0 || values.Capacity != 0) return 4;
        values.Capacity = 1;
        values.Add(new() { Key = 7 });
        return values.Count == 1 && values.Capacity == 1 && values[0].Key == 7 ? 0 : 5;
    }
}
