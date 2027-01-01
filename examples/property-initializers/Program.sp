class Leaf
{
    public int Number;
}

class Box
{
    public Leaf Storage;
    public int Extra { get; init; }
    public Leaf Value { set => Storage = value; }
}

struct Indexed
{
    public int Stored;
    public int this[int index] { set => Stored = Stored * 10 + index + value; }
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
        Box box = new()
        {
            Storage = new Leaf { Number = 1 },
            Value = new Leaf { Number = 3 },
            Extra = 4
        };
        int trace = 0;
        Indexed indexed = new()
        {
            [Mark(ref trace, 1)] = Mark(ref trace, 2),
            [0] = 4
        };
        return box.Storage.Number + box.Extra == 7 && trace == 12 && indexed.Stored == 34 ? 0 : 1;
    }
}
