using System;

readonly struct Pair
{
    public int Value { get; }
    public Pair((int left, int right) input) { Value = input.left + input.right; }
    public Pair((bool left, bool right) input) { Value = 0; }
}

readonly struct Mapped
{
    public int Value { get; }
    public Mapped((Func<int, int> map, int value) input) { Value = input.map(input.value); }
    public Mapped((int map, bool value) input) { Value = 0; }
}

class Leaf
{
    public int Value;
}

struct Owned
{
    public Leaf Item;
    public Owned(((Leaf item, int tag) row, int tag) input) { Item = input.row.item; }
    public Owned(((int item, bool tag) row, int tag) input) { Item = new(); }
}

static class Program
{
    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static int Main()
    {
        int trace = 0;
        Pair pair = new((Mark(ref trace, 3), Mark(ref trace, 4)));
        Mapped mapped = new((static n => n + 3, 4));
        Owned owned = new(((new() { Value = 7 }, 1), 2));
        return trace == 34 && pair.Value == 7 && mapped.Value == 7 && owned.Item.Value == 7 ? 0 : 1;
    }
}
