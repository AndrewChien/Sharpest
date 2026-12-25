using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class MultiSourceProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);

    public sealed record Output(string Implementation, string Export, int Rounds, int Seed, int Expected, int Actual);

    public static List<Output> Run(string sharpestPath, string rustPath)
    {
        var result = new List<Output>();
        foreach (var (name, path) in new[] { ("Sharpest", sharpestPath), ("Rust", rustPath) })
        {
            var library = NativeLibrary.Load(path);
            try
            {
                foreach (var export in new[] { "scalar", "fields", "owned" })
                {
                    var run = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(library, export));
                    foreach (var rounds in new[] { -1, 0, 1, 2, 31, 257, 4096 })
                    foreach (var seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue })
                    {
                        long a = seed & 65535, b = 3;
                        for (long i = 0; i < rounds; i++)
                            if ((i & 1) == 0) a = (a * 17 + i) % 65536;
                            else b = (b * 17 + i) % 65536;
                        var expected = (int)(a ^ b);
                        var actual = run(rounds, seed);
                        if (actual != expected) throw new InvalidOperationException($"{name}/{export}({rounds},{seed}): {actual} != {expected}");
                        result.Add(new(name, export, rounds, seed, expected, actual));
                    }
                }
            }
            finally { NativeLibrary.Free(library); }
        }
        return result;
    }
}
