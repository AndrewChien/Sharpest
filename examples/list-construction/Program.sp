using System.Collections.Generic;

class Entry
{
    public int Key;
}

static class Program
{
    static int Main()
    {
        int[] source = { 1, 7 };
        List<int> copy = new(collection: source) { [0] = 3, Capacity = 7 };
        if (copy.Count != 2 || copy.Capacity != 7 || source[0] != 1) return 1;

        List<int> appended = new(copy) { 9 };
        copy.Clear();
        if (appended.Count != 3 || appended.Capacity != 4) return 2;
        if (appended[0] != 3 || appended[1] != 7 || appended[2] != 9) return 3;

        List<Entry> owners = new(capacity: 0) { Capacity = 2 };
        owners.Add(new() { Key = 7 });
        return owners.Count == 1 && owners.Capacity == 2 && owners[0].Key == 7 ? 0 : 4;
    }
}
