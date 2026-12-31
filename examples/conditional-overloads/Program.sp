using System;

interface INumber<T> where T : INumber<T>
{
    static abstract implicit operator int(T value);
}

readonly record struct First(int Value) : INumber<First>
{
    public static implicit operator int(First value) => value.Value;
}

readonly record struct Second(int Value) : INumber<Second>
{
    public static implicit operator int(Second value) => value.Value;
}

static class Program
{
    static int Pick(int value) => value;
    static int Pick(bool value) => 0;
    static int Pick((int value, int extra) pair) => pair.value + pair.extra;
    static int Pick((bool value, int extra) pair) => 0;

    static int Forward<T, U>(T first, U second, bool flag)
        where T : INumber<T> where U : INumber<U> => Pick(flag ? first : second);

    static int Read(ReadOnlySpan<int> values) => values[0];
    static int Read(bool value) => 0;

    public static int Main()
    {
        bool flag = true;
        if (Pick(flag ? new First(7) : new Second(0)) != 7)
            return 1;

        if (Pick((flag ? new First(3) : new Second(0), 4)) != 7)
            return 2;

        if (Forward(new First(7), new Second(0), flag) != 7)
            return 3;

        int[] first = [7];
        int[] second = [0];
        int result = Read(flag ? first : second);
        return result == 7 && first[0] == 7 ? 0 : 4;
    }
}
