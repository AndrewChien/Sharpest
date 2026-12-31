readonly record struct Point(int X, int Y);

struct Mutable
{
    public int X;
    public int Y;

    public void Deconstruct(out int x, out int y)
    {
        x = X;
        y = Y;
        X++;
    }
}

class Leaf
{
    public int Value;

    public void Deconstruct(out int value, out int tag)
    {
        value = Value;
        tag = 4;
    }
}

class Factory
{
    public int Calls;

    public void Deconstruct(out Leaf first, out Leaf second)
    {
        Calls++;
        first = new Leaf { Value = 3 };
        second = new Leaf { Value = 4 };
    }
}

static class Program
{
    static int Main()
    {
        var input = (new Point(3, 4), 7);
        if (input is not ((>0 and var x, var y), 7)) return 1;
        if (x + y != 7) return 2;

        Mutable mutable = new() { X = 3, Y = 4 };
        if (mutable is not (3, 4)) return 3;
        if (mutable.X != 4) return 4;

        (int, int)? optional = (3, 4);
        if (optional is not (var left, var right)) return 5;
        if (left + right != 7) return 6;

        Factory factory = new();
        if (factory is not ((3, var firstTag), (4, var secondTag))) return 7;
        if (factory.Calls != 1) return 8;
        return firstTag + secondTag - 8;
    }
}
