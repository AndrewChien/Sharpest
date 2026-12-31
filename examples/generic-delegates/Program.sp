using System;

delegate T Transform<T>(T value);
delegate void Update<T>(ref T value);

static class Program
{
    static T Apply<T>(Transform<T> transform, T value) => transform(value);
    static T Identity<T>(T value) => value;

    static int Main()
    {
        Transform<int> increase = static value => value + 3;
        if (Apply(increase, 4) != 7) return 1;
        if (Apply(static value => value, 7) != 7) return 2;
        if (Apply(Identity<int>, 7) != 7) return 3;

        int counter = 6;
        Update<int> increment = static (ref int value) => value++;
        increment(ref counter);
        if (counter != 7) return 4;

        Func<int> factory = static () => 7;
        return Produce(factory) == 7 ? 0 : 5;
    }

    static T Produce<T>(Func<T> factory) => factory();
}
