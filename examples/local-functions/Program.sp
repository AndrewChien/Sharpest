using System;

static class Program
{
    static int Main()
    {
        // The declaration is visible throughout this block.
        const int OffsetAmount = 3;
        Func<int, int> transform = Plus;
        Func<int, int> identity = Identity;
        if (transform(4) != 7 || identity(7) != 7 || RoundTrip(7) != 7) return 1;

        int counter = 6;
        Increment(ref counter);
        ref int alias = ref Keep(ref counter);
        if (alias != 7) return 2;
        if (Offset(4) != 7 || Zero<int>() != 0) return 3;
        return 0;

        static int Plus(int value) => value + 3;
        static T Identity<T>(T value) => value;
        static void Increment(ref int value) => value++;
        static ref int Keep(ref int value) => ref value;
        static int Offset(int value, int amount = OffsetAmount) => value + amount;
        static T Zero<T>(T value = default(T)) where T : unmanaged => value;
    }

    static T RoundTrip<T>(T value)
    {
        return Local(value, false);
        static T Local<U>(T item, U ignored) => item;
    }
}
