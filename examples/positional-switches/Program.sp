readonly record struct Point(int X, int Y);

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
    public void Deconstruct(out Leaf first, out Leaf second)
    {
        first = new Leaf { Value = 3 };
        second = new Leaf { Value = 4 };
    }
}

static class Program
{
    static int Main()
    {
        int sum = (new Point(3, 4), 7) switch
        {
            ((>0 and var x, var y), 7) when x < 10 => x + y,
            _ => 0
        };
        if (sum != 7) return 1;

        int selected;
        switch ((true, 7))
        {
            case (true, var number): selected = number; break;
            case (false, _): selected = 0; break;
        }
        if (selected != 7) return 2;

        (int, int)? optional = (3, 4);
        int marker = 0;
        switch (optional)
        {
            case (var left, var right):
                marker = left + right;
                goto case null;
            case (null):
                break;
        }
        if (marker != 7) return 3;

        int owned = new Factory() switch
        {
            ((var first, 4), (var second, 4)) => first + second,
            _ => 0
        };
        return owned - 7;
    }
}
