class Leaf
{
    public int Number;
}

class Settings
{
    public readonly Leaf Storage = new();
    public int Scale { get; init; }
    public int Value
    {
        get => Scale;
        init => Scale = value;
    }
    public Leaf Item { init => Storage = value; }

    public Settings()
    {
        Value = 1;
    }
}

readonly struct Indexed
{
    public readonly int Stored;
    public int this[int index] { init => Stored = value + index; }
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
        Settings settings = new()
        {
            Item = new Leaf { Number = 7 },
            Value = 3
        };
        int trace = 0;
        Indexed indexed = new() { [Mark(ref trace, 1)] = Mark(ref trace, 2) };
        return settings.Storage.Number == 7 && settings.Value == 3 &&
            trace == 12 && indexed.Stored == 3 ? 0 : 1;
    }
}
