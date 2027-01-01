using System;

delegate T Factory<T>();

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static T Create<T>(Func<T> read) => read();
    static U Map<T, U>(Func<T, U> read, T value) => read(value);
    static U Compose<T, U>(Func<T, U> second, Func<T> first) => second(first());
    static T Apply<T>(Func<T, T> read) where T : unmanaged => read(default);
    static T Make<T>(Factory<T> read) => read();
    static T First<T>(Func<(T, T)> read) where T : unmanaged => read().Item1;
    static int Use(int value) => value;
    static int Use(byte value) => 0;

    public static int Main()
    {
        if (Create(() => 7) != 7)
            return 1;

        if (Map(value => value + 1, 6) != 7)
            return 2;

        if (Compose(value => value + 1, () => 6) != 7)
            return 3;

        if (Apply((int value) => value + 7) != 7)
            return 4;

        var pair = Create(() => (3, 4));
        if (pair.Item1 + pair.Item2 != 7)
            return 5;

        if (Use(First(() => ((byte)7, 0))) != 7)
            return 6;

        if (Create(int () => 7) != 7)
            return 7;

        Leaf leaf = Make(() => new Leaf { Value = 7 });
        return leaf.Value == 7 ? 0 : 8;
    }
}
