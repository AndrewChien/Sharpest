interface IIntSource<T> where T : IIntSource<T>
{
    static abstract implicit operator int(T value);
}

readonly record struct Bits(int Value) : IIntSource<Bits>
{
    public static implicit operator int(Bits value) => value.Value;
}

static class Program
{
    static int Shift(int value, int count) => value >>> count;
    static int Read<T>(T value, int count) where T : IIntSource<T> => value >>> count;

    static int Count(ref int calls)
    {
        calls++;
        return 29;
    }

    public static int Main()
    {
        const int maximum = -1 >>> 1;
        if (maximum != 2147483647 || Shift(-1, 32) != -1 || Shift(-1, -1) != 1)
            return 1;

        int value = -1;
        if ((value >> 29) != -1 || checked(value >>> 29) != 7)
            return 2;
        value >>>= 29;

        byte small = 255;
        int count = 5;
        small >>>= count;
        char? code = '\uffff';
        int? optionalCount = 13;
        checked { code >>>= optionalCount; }
        if (value != 7 || small != 7 || code.Value != (char)7)
            return 3;

        int calls = 0;
        int? missing = null;
        missing >>>= Count(ref calls);
        if (missing.HasValue || calls != 1 || Read(new Bits(-1), 29) != 7)
            return 4;
        return 0;
    }
}
