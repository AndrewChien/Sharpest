using Sharpest.Collections;

interface IParts
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    void Deconstruct(out int x, out int y);
}

readonly record struct Point(int X, int Y) : IParts;

class Leaf
{
    public int Value;
}

class Factory
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    public void Deconstruct(out Leaf first, out Leaf second)
    {
        first = new Leaf { Value = 3 };
        second = new Leaf { Value = 4 };
    }
}

struct Owner
{
    public Leaf Child;

    public void Deconstruct(out Leaf child, out int tag)
    {
        child = Child;
        Child = new Leaf { Value = 0 };
        tag = 4;
    }
}

static class Program
{
    static int Sum<T>(T[] values) where T : unmanaged, IParts
    {
        int sum = 0;
        foreach (var (x, y) in values) sum += x + y;
        return sum;
    }

    static int Take(Leaf value) => value.Value;

    static int Main()
    {
        Point[] points = { new(3, 4) };
        int sum = Sum(points);

        var entries = new (Leaf, Factory)[]
        {
            (new Leaf { Value = 3 }, new Factory())
        };
        foreach (var (original, (fresh, _)) in entries)
            sum += original.Value + Take(fresh);

        Owner[] owned = { new() { Child = new Leaf { Value = 3 } } };
        foreach (var (child, tag) in owned.IntoIter())
            sum += Take(child) + tag;

        return sum == 20 && entries[0].Item1.Value == 3 ? 0 : 1;
    }
}
