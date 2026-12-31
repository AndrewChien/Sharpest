using System;
using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        ReadOnlySpan<int> batch = [3, 4];
        List<int> values = new(8) { 1 };
        values.AddRange(collection: batch);
        values.AddRange(values);
        int sum = 0;
        for (int i = 0; i < values.Count; i++) sum += values[i];
        if (values.Count != 6 || values.Capacity != 8 || sum != 16) return 1;

        values.Clear();
        values.AddRange(batch);
        return values.Count == 2 && values.Capacity == 8 && values[0] == 3 && values[1] == 4 ? 0 : 2;
    }
}
