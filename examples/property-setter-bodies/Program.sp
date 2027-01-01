class Leaf
{
    public int Number;
}

class Inbox
{
    public Leaf Item;
    public Leaf Value { set => Item = value; }
}

struct Counter
{
    public int Stored;
    public int Value
    {
        get => Stored;
        set { Stored = value; value = 99; }
    }
    public int this[int index] { set => Stored = index * 10 + value; }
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
        Counter counter = new();
        int saved = (counter.Value = 7);
        if (saved != 7 || counter.Value != 7) return 1;

        Counter[] data = new Counter[1];
        int trace = 0;
        data[Mark(ref trace, 1) - 1][Mark(ref trace, 2)] = Mark(ref trace, 3);
        if (trace != 123 || data[0].Stored != 23) return 2;

        Inbox inbox = new() { Item = new Leaf { Number = 1 } };
        _ = inbox.Value = new Leaf { Number = 7 };
        return inbox.Item.Number == 7 ? 0 : 3;
    }
}
