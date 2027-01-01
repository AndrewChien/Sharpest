using System;

delegate int First();
delegate int Second();

static class Program
{
    static int Pick(Func<int> read) => read();
    static int Pick(Func<bool> read) => 0;

    static int Choose(First read, int tag) => read();
    static int Choose(Second read, byte tag) => 0;

    static T Map<T>(Func<T, T> read, T value) => read(value);
    static T Map<T>(Func<T, bool> read, T value) => value;

    public static int Main()
    {
        if (Pick(static int () => 7) != 7)
            return 1;

        if (Choose(int () => { return 7; }, 0) != 7)
            return 2;

        if (Map(int (int value) => value + 1, 6) != 7)
            return 3;

        bool flag = true;
        if (Pick(flag ? (int () => 7) : (int () => 0)) != 7)
            return 4;

        int key = 0;
        return Pick(key switch { 0 => int () => 7, _ => int () => 0 }) == 7 ? 0 : 5;
    }
}
