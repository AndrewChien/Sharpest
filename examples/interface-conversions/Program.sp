interface IDistance<T> where T : IDistance<T>
{
    static abstract implicit operator T(int value);

    static abstract explicit operator int(T value);
}

readonly record struct Distance(int Value) : IDistance<Distance>
{
    public static implicit operator Distance(int value) => new(value);

    public static explicit operator int(Distance value) => value.Value;
}

static class Program
{
    static T Create<T>(int value) where T : IDistance<T> => value;

    static int Read<T>(T value) where T : IDistance<T> => (int)value;

    static int Main()
    {
        Distance first = Create<Distance>(3);
        Distance second = Create<Distance>(4);
        return Read(first) + Read(second) == 7 ? 0 : 1;
    }
}
