interface ICounter
{
    int First { set; }
    int Second { set; }
}

struct Counter : ICounter
{
    public int Left;
    public int Right;

    public int First
    {
        set
        {
            Left = value;
            value = 99;
        }
    }

    public int Second { set => Right = value; }
    public int this[int row, int column] { set => Right = row * 10 + column + value; }
}

static class Program
{
    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static void Fill<T>(ref T counter) where T : ICounter
    {
        (counter.First, counter.Second) = (3, 4);
    }

    static int Main()
    {
        Counter counter = new();
        Fill(ref counter);
        if (counter.Left + counter.Right != 7)
            return 1;

        int trace = 0;
        var result = ((counter[column: Mark(ref trace, 1), row: Mark(ref trace, 2)], counter.First)
            = (Mark(ref trace, 3), Mark(ref trace, 4)));

        return trace == 1234 && counter.Right == 24 && counter.Left == 4
            && result.Item1 == 3 && result.Item2 == 4 ? 0 : 2;
    }
}
