using System;
using System.Collections.Generic;

class Leaf
{
    public int Key;
}

static class Program
{
    static void Trim<T>(ref List<T> values)
    {
        values.TrimExcess();
    }

    static int Main()
    {
        List<Leaf> values = new(16) { new() { Key = 1 }, new() { Key = 7 } };
        Trim(ref values);
        if (values.Count != 2 || values.Capacity != 2 || values[1].Key != 7) return 1;

        values.Clear();
        values.TrimExcess();
        if (values.Count != 0 || values.Capacity != 0) return 2;

        values.Add(new() { Key = 7 });
        if (values.Count != 1 || values.Capacity != 4) return 3;

        List<int> dense = new(10);
        for (int i = 0; i < 9; i++) dense.Add(i);
        dense.TrimExcess();
        if (dense.Count != 9 || dense.Capacity != 10) return 4;

        List<int> small = new(1);
        small.TrimExcess();
        if (small.Capacity != 1) return 5;

        List<Leaf> moved = values;
        return moved[0].Key == 7 ? 0 : 6;
    }
}
