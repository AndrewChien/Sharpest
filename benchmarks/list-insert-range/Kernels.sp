using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Kernels
{
    public static int Insert(ReadOnlySpan<int> source, Span<int> output, int initialCapacity, int index)
    {
        ReadOnlySpan<int> initial = [1, 2, 9];
        List<int> values = new(initialCapacity);
        values.AddRange(initial);
        values.InsertRange(index, source);
        CollectionsMarshal.AsSpan(values).CopyTo(output);
        return values.Count;
    }
}
