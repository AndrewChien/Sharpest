using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class RefLocalProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);

    public sealed class Output
    {
        public string Implementation { get; set; } = "";
        public string Export { get; set; } = "";
        public int Rounds { get; set; }
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
    }

    public static List<Output> Run(string sharpestPath, string rustPath)
    {
        var result = new List<Output>();
        var paths = new[] { sharpestPath, rustPath };
        var names = new[] { "Sharpest", "Rust" };
        for (int implementation = 0; implementation < paths.Length; implementation++)
        {
            var handle = NativeLibrary.Load(paths[implementation]);
            try
            {
                foreach (string export in new[] { "scalar", "fields", "owned" })
                {
                    var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, export));
                    foreach (int rounds in new[] { -1, 0, 1, 2, 31, 257, 4096 })
                    foreach (int seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue })
                    {
                        long first = seed & 65535, second = 3;
                        for (long step = 0; step < rounds; step++)
                        {
                            if (export == "scalar") first = (17 * first + step) % 65536;
                            else
                            {
                                long next = (first + second + step) % 65536;
                                first = 17 * next % 65536;
                                second = (next + 3) % 65536;
                            }
                        }
                        int expected = (int)(export == "scalar" ? first : first ^ second);
                        int actual = kernel(rounds, seed);
                        if (actual != expected) throw new InvalidOperationException($"{names[implementation]}/{export}({rounds},{seed}): {actual} != {expected}");
                        result.Add(new Output { Implementation = names[implementation], Export = export,
                            Rounds = rounds, Seed = seed, Expected = expected, Actual = actual });
                    }
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return result;
    }
}
