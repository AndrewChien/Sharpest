interface IGrid
{
    int this[int row, int column] { get; }
}

struct Grid : IGrid
{
    public int Stored;
    public int this[int row, int col]
    {
        get => Stored;
        set => Stored = value + row + col;
    }
}

readonly struct Coordinates
{
    public readonly int Stored;
    public int this[int row, int col] { init => Stored = row + col + value; }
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
        Grid grid = new() { [col: 2, row: 1] = 4 };
        int trace = 0;
        int result = grid[col: Mark(ref trace, 1), row: Mark(ref trace, 2)] += Mark(ref trace, 3);
        Coordinates coordinates = new() { [col: 2, row: 1] = 4 };
        return trace == 123 && result == 10 && grid.Stored == 13 &&
            Read(ref grid) == 13 && coordinates.Stored == 7 ? 0 : 1;
    }
}
