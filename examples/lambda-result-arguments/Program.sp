using System;

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static int Pick(Func<int> read) => read();
    static int Pick(Func<bool> read) => 0;

    static int Numeric(Func<bool, int> read) => read(true);
    static int Numeric(Func<bool, byte> read) => 0;

    static Leaf Make(Func<Leaf> read) => read();
    static Leaf Make(Func<int> read) => new();

    static int Read<T>(T value) => 7;
    static int Read(int value) => 0;
    static int Apply<T>(Func<T, int> read, T value) => read(value);
    static int Apply<T>(Func<T, bool> read, T value) => 0;
    static int Forward<T>(T value) => Apply(item => Read(item), value);

    public static int Main()
    {
        if (Pick(() => 7) != 7)
            return 1;

        if (Pick(() => { int value = 7; return value; }) != 7)
            return 2;

        if (Numeric(flag => { if (flag) return (byte)7; return 0; }) != 7)
            return 3;

        if (Forward(7) != 7)
            return 4;

        int key = 0;
        if (Pick(key switch { 0 => () => 7, _ => () => 0 }) != 7)
            return 5;

        Leaf leaf = Make(() => new Leaf { Value = 7 });
        return leaf.Value == 7 ? 0 : 6;
    }
}
