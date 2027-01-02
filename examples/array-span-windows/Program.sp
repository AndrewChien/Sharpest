using System;

static class Program
{
    static Span<T> Tail<T>(ref T[] source, Index startIndex) => source.AsSpan(startIndex: startIndex);

    static int Main()
    {
        int[] data = [10, 20, 30, 40, 50];
        Range middle = 1..^1;
        {
            var window = data.AsSpan(range: middle);
            window.Slice(length: 1, start: 1)[0] = 7;
        }
        if (data[2] != 7) return 1;

        {
            var tail = Tail<int>(ref data, ^2);
            tail[0] = 9;
        }
        if (data[3] != 9 || data.AsSpan(startIndex: ^0).Length != 0) return 2;
        return data.AsSpan(range: default).Length == 0 ? 0 : 3;
    }
}
