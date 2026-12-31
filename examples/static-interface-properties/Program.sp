using System;

interface IProfile<T>
{
    static abstract T Default { get; }
    static abstract Func<int, int> Transform { get; }
}

class Settings : IProfile<Settings>
{
    public int Offset;
    public static Settings Default => new() { Offset = 3 };
    public static Func<int, int> Transform => static value => value + 4;
}

static class Program
{
    static T Create<T>() where T : IProfile<T> => T.Default;
    static int Apply<T>(int value) where T : IProfile<T> => T.Transform(value);

    static int Main()
    {
        Settings settings = Create<Settings>();
        return Apply<Settings>(settings.Offset) == 7 ? 0 : 1;
    }
}
