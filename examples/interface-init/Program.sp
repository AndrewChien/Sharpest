interface IValue
{
    int Value { get; init; }
}

readonly struct Counter : IValue
{
    public int Value { get; init; }
}

interface IGrid
{
    int this[bool flag] { get; }
    int this[int row, int column] { init; }
}

struct Grid : IGrid
{
    public int Stored;

    public int this[byte row, int column] { init => Stored = 0; }
    public int this[int x, int y] { init => Stored = x * 10 + y + value; }
    public int this[bool enabled] => enabled ? Stored : 0;
}

static class Program
{
    static int Mark(ref int trace, int value)
    {
        trace = trace * 10 + value;
        return value;
    }

    static T CreateValue<T>(int value) where T : IValue, new()
        => new T { Value = value };

    static T CreateGrid<T>(ref int trace) where T : IGrid, new()
        => new()
        {
            [column: Mark(ref trace, 1), row: (byte)Mark(ref trace, 2)] = Mark(ref trace, 3)
        };

    static int Main()
    {
        Counter counter = CreateValue<Counter>(7);
        if (counter.Value != 7)
            return 1;

        int trace = 0;
        Grid grid = CreateGrid<Grid>(ref trace);
        return trace == 123 && grid.Stored == 24 ? 0 : 1;
    }
}
