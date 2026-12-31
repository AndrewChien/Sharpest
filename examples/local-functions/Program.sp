using System;

static class Program
{
    static int Main()
    {
        // The declaration is visible throughout this block.
        Func<int, int> transform = Plus;
        Func<int, int> identity = Identity<int>;
        if (transform(4) != 7 || identity(7) != 7 || RoundTrip(7) != 7) return 1;

        int counter = 6;
        Increment(ref counter);
        ref int alias = ref Keep(ref counter);
        if (alias != 7) return 2;
        return 0;

        static int Plus(int value) => value + 3;
        static T Identity<T>(T value) => value;
        static void Increment(ref int value) => value++;
        static ref int Keep(ref int value) => ref value;
    }

    static T RoundTrip<T>(T value)
    {
        return Local(value, false);
        static T Local<U>(T item, U ignored) => item;
    }
}
