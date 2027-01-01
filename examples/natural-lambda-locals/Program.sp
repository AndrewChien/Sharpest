using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    public static int Main()
    {
        var add = (int value) => value + 1;
        Func<int, int> copy = add;
        if (copy(6) != 7)
            return 1;

        var read = () => { return 7; };
        if (read() != 7)
            return 2;

        var work = static () => { };
        work();

        var create = Leaf () => new() { Value = 7 };
        Leaf leaf = create();
        return leaf.Value == 7 ? 0 : 3;
    }
}
