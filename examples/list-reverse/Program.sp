using System.Collections.Generic;

class Leaf
{
    public int Value;
}

struct Entry
{
    public Leaf Item;
    public int Code;
}

static class Program
{
    static void Flip<T>(ref List<T> values, int start, int count)
        => values.Reverse(count: count, index: start);

    static int Main()
    {
        List<Leaf> values = new(8) {
            new() { Value = 1 }, new() { Value = 2 },
            new() { Value = 7 }, new() { Value = 9 }
        };
        values.Reverse();
        Flip(ref values, 1, 2);
        values.Add(new() { Value = 11 });

        List<Entry> entries = new(4) {
            new() { Item = new() { Value = 1 }, Code = 10 },
            new() { Item = new() { Value = 7 }, Code = 70 }
        };
        entries.Reverse();

        List<Leaf> empty = new();
        empty.Reverse();
        empty.Reverse(0, 0);

        return values.Count == 5 && values.Capacity == 8 && values[0].Value == 9 &&
            values[1].Value == 2 && values[2].Value == 7 && values[3].Value == 1 && values[4].Value == 11 &&
            entries.Count == 2 && entries.Capacity == 4 && entries[0].Item.Value == 7 &&
            entries[0].Code == 70 && entries[1].Item.Value == 1 && entries[1].Code == 10 &&
            empty.Count == 0 && empty.Capacity == 0 ? 0 : 1;
    }
}
