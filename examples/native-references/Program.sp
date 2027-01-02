using System;
using System.Runtime.InteropServices;

static class Native
{
    [DllImport("reference_math.dll", EntryPoint = "accumulate")]
    public static extern void Accumulate(scoped in int input, scoped ref int total, out int previous);
}

static class Program
{
    static unsafe int Main()
    {
        int input = 7;
        int total = 10;
        Native.Accumulate(in input, ref total, out int previous);
        Console.WriteLine(total);
        Console.WriteLine(previous);
        return total == 17 && previous == 10 ? 0 : 1;
    }
}
