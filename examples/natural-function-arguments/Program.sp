using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static T Keep<T>(T value) => value;
    static T Same<T>(T value) => value;
    static int Seven() => 7;

    public static int Main()
    {
        var add = Keep((int value) => value + 1);
        if (add(6) != 7)
            return 1;

        var read = Keep(Seven);
        if (read() != 7)
            return 2;

        var identity = Keep(Same<int>);
        if (identity(7) != 7)
            return 3;

        var create = Keep(() => new Leaf { Value = 7 });
        Leaf leaf = create();
        return leaf.Value == 7 ? 0 : 4;
    }
}
