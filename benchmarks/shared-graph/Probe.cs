using System;
using System.Runtime.InteropServices;

public static class SharedGraphProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count, int seed);

    public static int Oracle(int count, int seed)
    {
        if (count <= 0) return seed & 65535;
        int checksum = seed & 65535;
        for (int i = 0; i < count; i++)
        {
            int left = (int)(((long)i * 17 + (seed & 65535)) % count);
            int right = (int)(((long)i * 31 + (seed & 65535)) % count);
            int value = (int)(((long)i * 13 + seed) & 65535);
            int leftValue = (int)(((long)left * 13 + seed) & 65535);
            int rightValue = (int)(((long)right * 13 + seed) & 65535);
            checksum = (int)(((long)checksum * 17 + value + (long)leftValue * 3 + (long)rightValue * 5) & 65535);
        }
        return checksum;
    }

    public static object Run(string path, string implementation, int count, int seed)
    {
        nint library = NativeLibrary.Load(path);
        try
        {
            var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(library, "shared_graph"));
            int expected = Oracle(count, seed);
            int actual = kernel(count, seed);
            if (actual != expected) throw new InvalidOperationException($"{implementation} output mismatch: {actual} != {expected}");
            return new { Implementation = implementation, Count = count, Seed = seed, Expected = expected, Actual = actual };
        }
        finally { NativeLibrary.Free(library); }
    }
}
