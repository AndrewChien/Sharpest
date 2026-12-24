using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class VariantPatternProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);
    public sealed record Output(string Implementation, string Export, int Rounds, int Seed, int Expected, int Actual);

    public static List<Output> Run(string directory)
    {
        var records = new List<Output>();
        foreach (var implementation in new[] { "sharpest", "rust" })
        {
            var handle = NativeLibrary.Load(System.IO.Path.Combine(directory, implementation+".dll"));
            try
            {
                foreach (string export in new[] { "scalar", "fields", "guarded", "retained" })
                {
                    var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, export));
                    foreach (int rounds in new[] { -1, 0, 1, 7, 8, 15, 16, 31, 32, 33, 257, 4096, 65536 })
                    foreach (int seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue, 63, 64, 127, 128, 511, 512, 1023, 1024, 4095, 4096 })
                    {
                        int expected = Expected(export, rounds, seed), actual = kernel(rounds, seed);
                        if (actual != expected) throw new Exception($"{implementation}/{export}/{rounds}/{seed}: {actual} != {expected}");
                        records.Add(new(implementation, export, rounds, seed, expected, actual));
                    }
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return records;
    }

    private static int Expected(string export, int rounds, int seed)
    {
        if (rounds < 0) return -1;
        long total = 0;
        for (long i = 0; i < rounds; i++)
        {
            int value = (int)((seed+17*i)&65535), payload = (3*value+1)&65535;
            if (export == "scalar") total += value%8 == 0 ? 31 : payload;
            else if (export == "fields") total += value%16 == 0 ? 31 : payload+3*((5*value+7)&65535);
            else if (export == "guarded") total += value%8 == 0 ? 31 : payload%2 == 0 ? payload+value : payload^value;
            else
            {
                for (int j = 0; j < 3+value%8; j++)
                {
                    int item = (value+13*j)&65535;
                    total += item%8 == 0 ? item+7 : (3*item+1)&65535;
                }
            }
        }
        return (int)(total&65535);
    }
}
