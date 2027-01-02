using System;
using System.Runtime.InteropServices;

static class Native
{
    [DllImport("buffer_math.dll", EntryPoint = "copy_add")]
    public static extern long CopyAdd(scoped ReadOnlySpan<int> source, scoped Span<int> destination, int delta);
}

static class Program
{
    static unsafe int Main()
    {
        int[] source = { 1, 2, 3 };
        Span<int> destination = stackalloc int[] { 0, 0, 0 };
        long sum = Native.CopyAdd(source, destination, 10);
        Console.WriteLine((int)sum);
        Console.WriteLine(destination[0]);
        Console.WriteLine(destination[2]);
        return sum == 6L && destination[0] == 11 && destination[2] == 13 ? 0 : 1;
    }
}
