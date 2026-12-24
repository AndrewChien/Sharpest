using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class VariantPatternCostMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);
    public sealed record Sample(string Export, int Rounds, int Seed, int Index, int Calls,
        long ElapsedTicks, string OutputsLittleEndianBase64, long ManagedAllocatedBytes, int[] ManagedCollections);

    public static List<Sample> Run(string path, int process)
    {
        if (!BitConverter.IsLittleEndian) throw new Exception("Little-endian output recording required.");
        var handle = NativeLibrary.Load(path);
        try
        {
            var kernels = new Dictionary<string, Kernel>();
            foreach (string name in new[] { "scalar", "fields", "guarded", "retained" })
                kernels[name] = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, name));
            var cases = (from name in kernels.Keys from rounds in new[] { 257, 65536 }
                         select (Name:name, Rounds:rounds, Calls:name == "retained"
                             ? rounds == 257 ? 64 : 2 : rounds == 257 ? 8192 : 128)).ToArray();
            foreach (var c in cases)
                for (int warmup = 0; warmup < 10; warmup++)
                    if (kernels[c.Name](c.Rounds, 7) != Expected(c.Name, c.Rounds, 7))
                        throw new Exception("warmup output");
            var random = new Random(692871+process);
            var result = new List<Sample>();
            for (int sample = 0; sample < 15; sample++)
            foreach (var c in cases.OrderBy(_ => random.Next()))
            {
                int seed = 7+13*sample;
                var outputs = new int[c.Calls];
                var kernel = kernels[c.Name];
                int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int call = 0; call < outputs.Length; call++) outputs[call] = kernel(c.Rounds, seed);
                long elapsed = Stopwatch.GetTimestamp()-start;
                allocated = GC.GetAllocatedBytesForCurrentThread()-allocated;
                int[] collections = { GC.CollectionCount(0)-gc0, GC.CollectionCount(1)-gc1, GC.CollectionCount(2)-gc2 };
                int expected = Expected(c.Name, c.Rounds, seed);
                if (outputs.Any(value => value != expected)) throw new Exception("timed output");
                var bytes = new byte[outputs.Length*4];
                Buffer.BlockCopy(outputs, 0, bytes, 0, bytes.Length);
                result.Add(new(c.Name, c.Rounds, seed, sample, c.Calls, elapsed, Convert.ToBase64String(bytes), allocated, collections));
            }
            return result;
        }
        finally { NativeLibrary.Free(handle); }
    }

    public static int Expected(string name, int rounds, int seed)
    {
        if (rounds < 0) return -1;
        long total = 0;
        for (long step = 0; step < rounds; step++)
        {
            int value = (int)((seed+17*step)&65535), payload = (3*value+1)&65535;
            if (name == "scalar") total += value%8 == 0 ? 31 : payload;
            else if (name == "fields") total += value%16 == 0 ? 31 : payload+3*((5*value+7)&65535);
            else if (name == "guarded") total += value%8 == 0 ? 31 : payload%2 == 0 ? payload+value : payload^value;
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
