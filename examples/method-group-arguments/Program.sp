using System;
using Sharpest.CompilerServices;

[return: BorrowedFrom("values")]
delegate ReadOnlySpan<int> View(ReadOnlySpan<int> values);
delegate int Count(ReadOnlySpan<int> values);

static class Program
{
    static int Seven() => 7;
    static int Zero() => 0;
    static int Pick(Func<int> read) => read();
    static int Pick(Func<bool> read) => 0;

    static T Identity<T>(T value) => value;
    static T Map<T>(Func<T, T> read, T value) => read(value);
    static T Map<T>(Func<T, bool> read, T value) => value;

    static bool Read(int value) => false;
    static T Read<T>(T value) => value;
    static int From(Func<int, int> read) => read(7);
    static int From(Action read) => 0;

    static ReadOnlySpan<int> Same(ReadOnlySpan<int> values) => values;
    static int Observe(View read, ReadOnlySpan<int> values) => read(values)[0];
    static int Observe(Count read, ReadOnlySpan<int> values) => 0;

    public static int Main()
    {
        if (Pick(Seven) != 7)
            return 1;

        if (Map(Identity, 7) != 7)
            return 2;

        bool flag = true;
        if (Pick(flag ? Seven : Zero) != 7)
            return 3;

        int key = 0;
        if (Pick(key switch { 0 => Seven, _ => Zero }) != 7 || From(Read) != 7)
            return 4;

        int[] values = [7];
        int result = Observe(Same, values);
        return result == 7 && values[0] == 7 ? 0 : 5;
    }
}
