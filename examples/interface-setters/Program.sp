interface IValue
{
    int Value { get; set; }
}

struct Counter : IValue
{
    public int Value { get; set; }
}

interface IGrid
{
    int this[bool flag] { get; }
    int this[int row, int column] { get; set; }
}

struct Grid : IGrid
{
    public int Stored;
    public int Calls;

    public int this[int row, int col]
    {
        get
        {
            Calls = Calls * 10 + 8;
            return Stored + row * 10 + col;
        }
        set
        {
            Calls = Calls * 10 + 9;
            Stored = value - row * 10 - col;
        }
    }

    public int this[bool enabled] => enabled ? Stored : 0;
}

static class Program
{
    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static int AddValue<T>(ref T counter) where T : IValue => counter.Value += 4;

    static int AddGrid<T>(ref T grid, ref int trace) where T : IGrid
        => grid[column: Mark(ref trace, 1), row: Mark(ref trace, 2)] += Mark(ref trace, 3);

    static int Main()
    {
        Counter counter = new() { Value = 3 };
        if (AddValue(ref counter) != 7 || counter.Value != 7)
            return 1;

        Grid grid = new() { Stored = 1 };
        int trace = 0;
        int result = AddGrid(ref grid, ref trace);
        return trace == 123 && result == 25 && grid.Stored == 4 && grid.Calls == 89 ? 0 : 1;
    }
}
