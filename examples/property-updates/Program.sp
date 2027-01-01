struct Counter
{
    public int Stored;
    public int Reads;
    public int Writes;
    public int Value
    {
        get { Reads++; return Stored; }
        set { Writes++; Stored = value; value = 99; }
    }
    public int this[int index]
    {
        get => Stored + index;
        set => Stored = value - index;
    }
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
        Counter counter = new() { Stored = 3 };
        int sum = (counter.Value += 4);
        int old = counter.Value++;
        int next = --counter.Value;
        if (sum != 7 || old != 7 || next != 7 || counter.Stored != 7) return 1;
        if (counter.Reads != 3 || counter.Writes != 3) return 2;

        Counter[] data = new Counter[1];
        int trace = 0;
        int result = (data[Mark(ref trace, 1) - 1][Mark(ref trace, 2)] += Mark(ref trace, 3));
        return trace == 123 && result == 5 && data[0].Stored == 3 ? 0 : 3;
    }
}
