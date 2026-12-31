using System;

class Leaf
{
    public int Value;
}

class Bundle
{
    public Leaf Item = new() { Value = 1 };
    public Bundle() : this(3) { Item.Value += 3; }
    private Bundle(int add) { Item.Value += add; }
}

struct Ticket
{
    public int Value;
    public Ticket(ref int trace) : this(right: Mark(ref trace, 4), left: Mark(ref trace, 3)) { }
    private Ticket(int left, int right) { Value = left + right; }

    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }
}

readonly ref struct Reader
{
    public readonly ReadOnlySpan<int> Values;
    public Reader(in int[] input) : this(input, 0) { }
    private Reader(ReadOnlySpan<int> input, int tag) { Values = input; }
}

static class Program
{
    static int Main()
    {
        Bundle bundle = new();
        int trace = 0;
        Ticket ticket = new(ref trace);
        int[] input = [7];
        Reader reader = new(in input);
        return bundle.Item.Value == 7 && ticket.Value == 7 && trace == 43 && reader.Values[0] == 7 ? 0 : 1;
    }
}
