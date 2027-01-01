using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static U Pick<U>(Func<int, U> read, int tag) => read(0);
    static U Pick<U>(Func<bool, U> read, bool tag) => read(false);

    static U FromTuple<U>((Func<int, U>, byte) input) => input.Item1(0);
    static U FromTuple<U>((Func<bool, U>, bool) input) => input.Item1(false);

    static int Read() => 0;
    static U WithFactory<U>(Func<int, U> read, Func<int> first) => read(0);
    static U WithFactory<U>(Func<bool, U> read, Func<bool> first) => read(false);

    public static int Main()
    {
        if (Pick(value => value + 7, 0) != 7)
            return 1;

        if (Pick(tag: 0, read: value => value + 7) != 7)
            return 2;

        if (FromTuple((value => value + 7, 7)) != 7)
            return 3;

        if (WithFactory(value => value + 7, Read) != 7)
            return 4;

        Leaf leaf = Pick(value => new Leaf { Value = value + 7 }, 0);
        return leaf.Value == 7 ? 0 : 5;
    }
}
