interface INumber<T> where T : INumber<T>
{
    static abstract implicit operator int(T value);
}

readonly record struct Number(int Value) : INumber<Number>
{
    public static implicit operator int(Number value) => value.Value;
    public static implicit operator Number(int value) => new(value);
}

struct Count
{
    public int Value;
    public static implicit operator Count(byte value) => new() { Value = 0 };
    public static implicit operator Count(int value) => new() { Value = value };
}

static class Program
{
    static int Read<T>(T value, bool flag) where T : INumber<T>
    {
        var result = flag ? value : 1000;
        return result;
    }

    public static int Main()
    {
        bool flag = true;
        byte small = 7;
        int other = 1000;
        Count result = flag ? small : other;
        if (result.Value != 7)
            return 1;

        int? optional = flag ? null : (int?)7;
        if (optional.HasValue)
            return 2;

        (int first, int common) left = (3, 4);
        (int other, int common) right = (1000, 0);
        var pair = flag ? left : right;
        if (pair.Item1 + pair.common != 7)
            return 3;

        return Read(new Number(7), flag) == 7 ? 0 : 4;
    }
}
