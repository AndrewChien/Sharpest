using System;

readonly record struct First(int Value)
{
    public static implicit operator int(First value) => value.Value;
}

readonly record struct Second(int Value)
{
    public static implicit operator int(Second value) => value.Value;
}

static class Program
{
    static int Pick(int value) => value;
    static int Pick(bool value) => 0;
    static int Pick((int, int) value) => value.Item1 + value.Item2;

    static int Narrow(byte value) => value;
    static int Narrow(bool value) => 0;

    static T Select<T>(T value, T fallback) => value;
    static T Select<T>(bool value, T fallback) => fallback;

    static int Read(ReadOnlySpan<int> values) => values[0];
    static int Read(bool value) => 0;

    public static int Main()
    {
        int key = 0;
        if (Pick(key switch { 0 => new First(7), _ => new Second(0) }) != 7)
            return 1;

        bool flag = true;
        if (Narrow(flag switch { true => 7, false => 0 }) != 7)
            return 2;

        if (Pick((key switch { 0 => new First(3), _ => new Second(0) }, 4)) != 7)
            return 3;

        if (Select(key switch { 0 => new First(7), _ => new Second(0) }, 0) != 7)
            return 4;

        int[] first = [7];
        int[] second = [0];
        int result = Read(key switch { 0 => first, _ => second });
        return result == 7 && first[0] == 7 ? 0 : 5;
    }
}
