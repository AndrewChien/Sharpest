using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
public static class SharedGraphMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Kernel(int count, int seed);
    public sealed class Sample { public int Count { get; set; } public int Seed { get; set; } public int Index { get; set; } public int Calls { get; set; } public long ElapsedTicks { get; set; } public string OutputsLittleEndianBase64 { get; set; } = ""; }
    public static List<Sample> Run(string path, int process, int samples)
    {
        if (!BitConverter.IsLittleEndian) throw new InvalidOperationException("Little-endian output recording required.");
        nint handle = NativeLibrary.Load(path);
        try {
            var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, "shared_graph"));
            var cases = new[] { (Count: 257, Calls: 1024), (Count: 65536, Calls: 16), (Count: 1048576, Calls: 1) };
            foreach (var c in cases) for (int i = 0; i < 3; i++) if (kernel(c.Count, 7) != SharedGraphProbe.Oracle(c.Count, 7)) throw new InvalidOperationException("warmup output mismatch");
            var random = new Random(7411 + process); var result = new List<Sample>();
            for (int sample = 0; sample < samples; sample++) foreach (var c in cases.OrderBy(_ => random.Next())) {
                int seed = 7 + sample * 13; var outputs = new int[c.Calls]; long start = Stopwatch.GetTimestamp();
                for (int call = 0; call < outputs.Length; call++) outputs[call] = kernel(c.Count, seed);
                long elapsed = Stopwatch.GetTimestamp() - start; int expected = SharedGraphProbe.Oracle(c.Count, seed);
                if (outputs.Any(value => value != expected)) throw new InvalidOperationException("timed output mismatch");
                var bytes = new byte[outputs.Length * sizeof(int)]; Buffer.BlockCopy(outputs, 0, bytes, 0, bytes.Length);
                result.Add(new Sample { Count = c.Count, Seed = seed, Index = sample, Calls = c.Calls, ElapsedTicks = elapsed, OutputsLittleEndianBase64 = Convert.ToBase64String(bytes) });
            }
            return result;
        } finally { NativeLibrary.Free(handle); }
    }
}
