using System;

public static class Kernels
{
    static ReadOnlySpan<int> Data() => [1, 3, 4, 9];

    public static int Read(int index)
    {
        var data = Data();
        return data[index];
    }
}
