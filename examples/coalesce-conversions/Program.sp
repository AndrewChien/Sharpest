interface IIntResult<T> where T : IIntResult<T>
{
    static abstract implicit operator T(int value);
}

readonly record struct Count(int Value) : IIntResult<Count>
{
    public static implicit operator Count(int value) => new(value);
}

static class Program
{
    static T Resolve<T>(byte? value, T fallback) where T : IIntResult<T> => value ?? fallback;

    static int Next(ref int calls)
    {
        calls++;
        return 1000;
    }

    public static int Main()
    {
        byte? present = 7;
        byte? missing = null;
        int calls = 0;
        int first = present ?? Next(ref calls);
        int second = missing ?? Next(ref calls);
        if (first != 7 || second != 1000 || calls != 1)
            return 1;

        int? optionalFallback = null;
        int? lifted = present ?? optionalFallback;
        int? absent = missing ?? optionalFallback;
        if (lifted.Value != 7 || absent.HasValue)
            return 2;

        (byte, int)? pair = null;
        int wide = 3;
        var sum = pair ?? (wide, 4);
        if (sum.Item1 + sum.Item2 != 7)
            return 3;

        Count converted = Resolve(present, new Count(1000));
        Count fallback = Resolve(missing, new Count(7));
        return converted.Value == 7 && fallback.Value == 7 ? 0 : 4;
    }
}
