using System;
using System.Collections.Generic;

static class Program
{
    static ReadOnlySpan<int> Row(in int[][] rows, int index) => rows[index];

    static int[] Replace(ref int[] target, int[] value)
    {
        int[] previous = target;
        target = value;
        return previous;
    }

    static int Main()
    {
        List<int[]> pending = new(2) { new[] { 3, 5 }, new[] { 7 } };
        int[][] rows = pending.IntoArray();
        ReadOnlySpan<int> first = Row(in rows, 0);
        int sum = first[0] + first[1];
        int[] previous = Replace(ref rows[1], [11, 13]);
        return sum == 8 && previous[0] == 7 && rows[1][1] == 13 ? 0 : 1;
    }
}
