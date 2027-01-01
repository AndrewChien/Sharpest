class Leaf
{
    public int Number;
}

struct Cache
{
    public int Reads;
    public int Writes;
    public int? Stored;
    public int? Value
    {
        get { Reads++; return Stored; }
        set { Writes++; Stored = value; value = null; }
    }
}

struct Sink
{
    public Leaf? Stored;
    public Leaf? Value
    {
        get => null;
        set => Stored = value;
    }
}

struct Indexed
{
    public int? Stored;
    public int? this[int index]
    {
        get => Stored;
        set => Stored = value + index;
    }
}

static class Program
{
    static int Fail()
    {
        int zero = 0;
        return 1 / zero;
    }

    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static int Main()
    {
        Cache cache = new();
        int first = cache.Value ??= 7;
        int saved = cache.Value ??= Fail();
        Indexed indexed = new();
        int trace = 0;
        int result = indexed[Mark(ref trace, 1)] ??= Mark(ref trace, 2);
        Sink sink = new();
        sink.Value ??= new Leaf { Number = 7 };
        Leaf owned = sink.Stored ?? new Leaf();
        return first == 7 && saved == 7 && cache.Reads == 2 && cache.Writes == 1 &&
            trace == 12 && result == 2 && indexed.Stored == 3 && owned.Number == 7 ? 0 : 1;
    }
}
