using System;
using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        ReadOnlySpan<int> batch = [3, 4];
        List<int> values = new(8) { 1, 9 };
        values.InsertRange(collection: batch, index: 1);
        if (values.Count != 4 || values[0] != 1 || values[1] != 3 || values[2] != 4 || values[3] != 9) return 1;

        values.InsertRange(2, values);
        int[] expected = [1, 3, 1, 3, 4, 9, 4, 9];
        if (values.Count != 8 || values.Capacity != 8) return 2;
        for (int i = 0; i < values.Count; i++)
            if (values[i] != expected[i]) return 3;
        return 0;
    }
}
