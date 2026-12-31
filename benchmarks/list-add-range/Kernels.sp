using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Kernels
{
    public static int Append(ReadOnlySpan<int> source, Span<int> output, int initialCapacity)
    {
        List<int> values = new(initialCapacity);
        values.AddRange(source);
        values.AddRange(source);
        CollectionsMarshal.AsSpan(values).CopyTo(output);
        return values.Count;
    }
}
