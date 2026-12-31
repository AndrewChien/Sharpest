using System;
using System.Collections.Generic;

static class Program
{
    static int Sum(ReadOnlySpan<int> values) => values[0] + values[1];

    static int Main()
    {
        int[] source = [3, 4];
        int[] array = [1, ..source, 9];
        if (array.Length != 4 || array[1] + array[2] != 7) return 1;
        array[1] = 5;
        if (source[0] != 3) return 2;

        List<int> list = [0, ..source, 8];
        if (list.Count != 4 || list.Capacity != 4) return 3;

        Span<int> stack = [1, ..source, 9];
        stack[1] = 5;
        if (source[0] != 3 || stack[2] != 4) return 4;

        ReadOnlySpan<int> copy = [..source];
        if (Sum(copy) != 7 || Sum([3, 4]) != 7) return 5;

        int[] input = [3, 4];
        return input switch
        {
            [var x, var y] => x + y == 7 ? 0 : 6,
            _ => 7
        };
    }
}
