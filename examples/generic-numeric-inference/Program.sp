using System;

static class Program
{
    static int Main()
    {
        // The inferred T is double, even though the first argument is int.
        var value = First(7, 0d);
        if (Kind(value) != 2 || value != 7) return 1;

        Func<double, double> next = Math.BitIncrement;
        if (Apply(next, 1) <= 1) return 2;

        // An available lambda result participates in the same inference.
        var fallback = Choose(false, 7, () => 0L);
        if (Kind(fallback) != 3 || fallback != 7) return 3;

        // The factory determines U before the other callback determines T.
        var created = Create(0, flag => flag ? 7d : 0d, () => true);
        if (Kind(created) != 2 || created != 7) return 4;

        int trace = 0;
        var ordered = First(second: NextDouble(ref trace, 2), first: NextInt(ref trace, 1));
        return trace == 21 && Kind(ordered) == 2 && ordered == 1 ? 0 : 5;
    }

    static T First<T>(T first, T second) => first;
    static T Apply<T>(Func<T, T> f, T x) => f(x);
    static T Choose<T>(bool useFactory, T fallback, Func<T> factory) => useFactory ? factory() : fallback;
    static T Create<T, U>(T fallback, Func<U, T> make, Func<U> factory) => make(factory());

    static int Kind(int value) => 1;
    static int Kind(double value) => 2;
    static int Kind(long value) => 3;
    static int NextInt(ref int trace, int digit) { trace = trace * 10 + digit; return digit; }
    static double NextDouble(ref int trace, int digit) { trace = trace * 10 + digit; return digit; }
}
