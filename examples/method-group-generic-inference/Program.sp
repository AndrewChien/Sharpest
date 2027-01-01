using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static int Seven() => 7;
    static int Six() => 6;
    static T Identity<T>(T value) => value;
    static Leaf Make() => new() { Value = 7 };
    static T Create<T>(Func<T> read) => read();
    static U Map<T, U>(Func<T, U> read, T value) => read(value);
    static U Compose<T, U>(Func<T, U> second, Func<T> first) => second(first());

    static bool Read(int value) => false;
    static T Read<T>(T value) => value;
    static int Use(bool value) => 7;
    static int Use(int value) => 0;

    public static int Main()
    {
        if (Create(Seven) != 7)
            return 1;

        if (Map(Identity, 7) != 7)
            return 2;

        if (Compose(Identity, () => 7) != 7)
            return 3;

        if (Compose(value => value + 1, Six) != 7)
            return 4;

        if (Use(Map(Read, 7)) != 7)
            return 5;

        Leaf leaf = Create(Make);
        return leaf.Value == 7 ? 0 : 6;
    }
}
