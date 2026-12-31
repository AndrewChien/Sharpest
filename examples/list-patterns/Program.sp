using System;
using System.Collections.Generic;

readonly struct Numbers
{
    public int Count => 2;
    public int this[int index] => index + 3;
}

static class Program
{
    static int Main()
    {
        int[] data = { 1, 3, 4, 9 };
        if (data is not [1, .. var middle, 9]) return 1;
        if (middle[0] + middle[1] != 7) return 2;
        middle[0] = 5;
        if (data[1] != 3) return 3;

        Span<int> view = data;
        if (view is not [1, .. [var x, var y], 9]) return 4;
        if (x + y != 7) return 5;

        List<int> values = new(4) { 1, 3, 4, 9 };
        if (values is not [1, .. var copy, 9]) return 6;
        if (copy.Count != 2 || copy[0] + copy[1] != 7) return 7;

        Numbers numbers = new();
        if (numbers is not [var left, var right]) return 8;
        if (left + right != 7) return 9;

        int[] input = { 7 };
        int result = input switch
        {
            [] => 0,
            [var head, ..] => head
        };
        return result == 7 ? 0 : 10;
    }
}
