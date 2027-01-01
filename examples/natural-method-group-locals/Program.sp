using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static int Seven() => 7;
    static T Same<T>(T value) => value;
    static Leaf Make() => new() { Value = 7 };
    static void Touch() { }

    public static int Main()
    {
        var read = Seven;
        Func<int> copy = read;
        if (copy() != 7)
            return 1;

        var identity = Same<int>;
        if (identity(7) != 7)
            return 2;

        var work = Touch;
        work();
        var create = Make;
        Leaf leaf = create();
        return leaf.Value == 7 ? 0 : 3;
    }
}
