using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static Func<int, int> MakeAdder()
    {
        const int Offset = 3;
        int Add(int value) => value + Offset;
        return Add;
    }

    static T Forward<T>(T value)
    {
        T Keep<U>(T item, U ignored) => item;
        return Keep(value, false);
    }

    public static int Main()
    {
        const int Seven = 7;
        int CountDown(int value) => value == 0 ? Seven : CountDown(value - 1);
        Leaf Create(int value) => new() { Value = value };

        static int Outer()
        {
            int Read() => 7;
            return Read();
        }

        Leaf item = Create(CountDown(2));
        Func<int, int> add = MakeAdder();
        return item.Value == 7 && add(Forward(4)) == 7 && Outer() == 7 ? 0 : 1;
    }
}
