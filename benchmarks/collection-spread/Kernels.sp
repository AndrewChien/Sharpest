using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Kernels
{
    public static int Copy(ReadOnlySpan<int> source, Span<int> output)
    {
        List<int> values = [1, ..source, 9];
        CollectionsMarshal.AsSpan(values).CopyTo(output);
        return values.Count;
    }
}
