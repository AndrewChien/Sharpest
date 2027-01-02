using System;

static class Program
{
    static Span<T> Cut<T>(Span<T> data, Range window) => data[window];

    static int Main()
    {
        Index last = ^1;
        Range middle = 1..^1;
        Span<int> data = stackalloc int[] { 10, 20, 30, 40, 50 };
        var view = Cut<int>(data, middle);
        view[last] = 7;
        if (data[3] != 7) return 1;

        var bounds = middle.GetOffsetAndLength(data.Length);
        if (bounds.Offset != 1 || bounds.Length != 3) return 2;

        int[] owner = [10, 20, 30, 40, 50];
        int[] copy = owner[middle];
        copy[last] = 8;
        return owner[3] == 40 && copy[2] == 8 ? 0 : 3;
    }
}
