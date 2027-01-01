using System;

interface INumber<T> where T : INumber<T>
{
    static abstract implicit operator int(T value);
}

readonly record struct Number(int Value) : INumber<Number>
{
    public static implicit operator int(Number value) => value.Value;
}

readonly record struct BidirectionalNumber(int Value) : INumber<BidirectionalNumber>
{
    public static implicit operator int(BidirectionalNumber value) => value.Value;
    public static implicit operator BidirectionalNumber(int value) => new(value);
}

struct Count
{
    public int Value;
    public static implicit operator Count(byte value) => new() { Value = 0 };
    public static implicit operator Count(int value) => new() { Value = value };
}

static class Program
{
    static int Read<T>(T input, int key) where T : INumber<T>
    {
        var value = key switch { 0 => input, _ => 1000 };
        return value;
    }

    static int Read(ReadOnlySpan<int> values) => values[0];
    static int Read(bool value) => 0;
    static int? Optional(bool present) => present ? 7 : null;

    public static int Main()
    {
        int key = 0;
        var value = key switch { 0 => new Number(7), _ => 1000 };
        if (value != 7)
            return 1;

        Count count = key switch { 0 => (byte)7, _ => 1000 };
        if (count.Value != 7)
            return 2;

        bool flag = true;
        byte small = flag switch { true => 7, false => 0 };
        if (small != 7 || Optional(flag).Value != 7)
            return 3;

        (byte first, int common) left = (3, 4);
        (int other, int common) right = (1000, 0);
        var pair = key switch { 0 => left, _ => right };
        if (pair.Item1 + pair.common != 7 || Read(new BidirectionalNumber(7), key) != 7)
            return 4;

        int[] first = [7];
        int[] second = [0];
        int result = Read(key switch { 0 => first, _ => second });
        return result == 7 && first[0] == 7 ? 0 : 5;
    }
}
