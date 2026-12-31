using System;

public static class Kernels
{
    static ReadOnlySpan<int> Select(ReadOnlySpan<int> a, ReadOnlySpan<int> b, ReadOnlySpan<int> c, int key)
        => key switch { < 0 => a, 0 => b, _ => c };

    public static int Read(int key, int index)
    {
        ReadOnlySpan<int> a = [3, 5, 7, 9];
        ReadOnlySpan<int> b = [11, 13, 17, 19];
        ReadOnlySpan<int> c = [23, 29, 31, 37];
        var selected = Select(a, b, c, key);
        if (index < 0 || index >= 4) return -1;
        return selected[index];
    }
}
