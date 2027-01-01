interface IGrid
{
    int this[bool flag] { get; }
    int this[int row, int column] { get; }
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

    static int Read<T>(ref T grid) where T : IGrid => grid[column: 1, row: 2];

    static int Main()
    {
        Grid grid = new() { Stored = 1 };
        int trace = 0;
        int result = grid[col: Mark(ref trace, 1), row: Mark(ref trace, 2)] += Mark(ref trace, 3);
        if (trace != 123 || result != 25 || grid.Stored != 4 || grid.Calls != 89)
            return 1;
        return Read(ref grid) == 25 && grid[true] == 4 ? 0 : 1;
    }
}
