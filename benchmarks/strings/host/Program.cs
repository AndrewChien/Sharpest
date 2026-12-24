using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if (args.Length != 5) throw new ArgumentException("costs|memory binary|- implementation index output");
var (mode, binary, implementation, index, output) = (args[0], args[1], args[2], int.Parse(args[3]), args[4]);
if (File.Exists(output)) throw new IOException("Evidence already exists.");
if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
    throw new PlatformNotSupportedException("Windows x64 required.");
var metadata = new Dictionary<string, object?>
{
    ["PrimaryBaseline"] = "Rust", ["FullAcceptance"] = false, ["Mode"] = mode,
    ["Implementation"] = implementation, ["ProcessIndex"] = index, ["PID"] = Environment.ProcessId,
    ["RecordedAt"] = DateTimeOffset.Now.ToString("o"),
    ["BinarySHA256"] = binary == "-" ? null : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary))),
    ["HostSHA256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(AppendMeasure).Assembly.Location))),
    ["HostRuntime"] = RuntimeInformation.FrameworkDescription, ["HostArchitecture"] = "X64",
    ["ServerGC"] = System.Runtime.GCSettings.IsServerGC,
    ["TieredCompilation"] = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"] = Environment.GetEnvironmentVariable("DOTNET_TieredPGO")
};
switch (mode)
{
    case "costs":
        metadata["StopwatchFrequency"] = Stopwatch.Frequency;
        metadata["WarmupsPerCase"] = 10;
        metadata["SamplesPerCase"] = 15;
        metadata["Samples"] = AppendMeasure.Timing(binary, index);
        break;
    case "memory":
        metadata["Observations"] = AppendMeasure.Memory(binary);
        break;
    default: throw new ArgumentException("Unknown mode.");
}
metadata["CompletedAt"] = DateTimeOffset.Now.ToString("o");
using var file = new FileStream(output, FileMode.CreateNew);
using var gzip = new GZipStream(file, CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip, metadata);

static class AppendMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count, int kind);
    public sealed record Sample(string Export, int Count, int Kind, int Index, int Calls, long ElapsedTicks,
        string OutputsLittleEndianBase64, long ManagedAllocatedBytes, int[] ManagedCollections);
    public sealed record Snapshot(string Stage, long WorkingSet, long PeakWorkingSet, long PrivateBytes);

    private static int Expected(string export, int count, int kind)
    {
        string[] pieces = ["A", "中", "😀", "e\u0301\0"];
        byte[] bytes = Encoding.UTF8.GetBytes(pieces[kind]);
        int repeats = export == "self_append" ? 1 << count : export == "dynamic_append" ? count + 1 : count;
        int hash = 17;
        for (int i = 0; i < repeats; i++)
            foreach (byte value in bytes) hash = unchecked(hash * 16777619) ^ value;
        return (hash ^ (repeats * bytes.Length)) & int.MaxValue;
    }

    public static List<Sample> Timing(string binary, int processIndex)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Little-endian recording required.");
        nint module = NativeLibrary.Load(binary);
        try
        {
            string[] exports = ["append", "concat_loop", "self_append", "dynamic_append"];
            var kernels = exports.ToDictionary(name => name,
                name => Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module, name)));
            var cases = (from name in exports from scale in new[] { 0, 1 } from kind in Enumerable.Range(0, 4)
                         let count = name == "self_append" ? scale == 0 ? 8 : 16
                             : scale == 0 ? 257 : name == "concat_loop" ? 4096 : 65536
                         select (Name: name, Count: count, Kind: kind, Calls: scale == 0 ? 2048 : 8,
                             Expected: Expected(name, count, kind))).ToArray();
            foreach (var c in cases)
                for (int i = 0; i < 10; i++)
                    if (kernels[c.Name](c.Count, c.Kind) != c.Expected) throw new Exception("Warmup output mismatch.");
            var random = new Random(694327 + processIndex);
            var samples = new List<Sample>();
            for (int sample = 0; sample < 15; sample++)
            foreach (var c in cases.OrderBy(_ => random.Next()))
            {
                var outputs = new int[c.Calls];
                var kernel = kernels[c.Name];
                int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < outputs.Length; i++) outputs[i] = kernel(c.Count, c.Kind);
                long elapsed = Stopwatch.GetTimestamp() - start;
                allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                int[] collections = [GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2];
                if (outputs.Any(value => value != c.Expected)) throw new Exception("Timed output mismatch.");
                var bytes = new byte[outputs.Length * 4];
                Buffer.BlockCopy(outputs, 0, bytes, 0, bytes.Length);
                samples.Add(new(c.Name, c.Count, c.Kind, sample, c.Calls, elapsed,
                    Convert.ToBase64String(bytes), allocated, collections));
            }
            return samples;
        }
        finally { NativeLibrary.Free(module); }
    }

    public static object Memory(string binary)
    {
        const int count = 1048576, kind = 2;
        int expected = Expected("append", count, kind);
        using var process = Process.GetCurrentProcess();
        var snapshots = new List<Snapshot>();
        Capture("Probe");
        snapshots.Clear();
        Capture("BeforeLoad");
        nint module = binary == "-" ? 0 : NativeLibrary.Load(binary);
        try
        {
            Kernel? kernel = module == 0 ? null
                : Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module, "append"));
            Capture("AfterLoad");
            for (int i = 0; i < 3; i++)
                if ((kernel?.Invoke(count, kind) ?? 0) != (kernel is null ? 0 : expected))
                    throw new Exception("Memory warmup output mismatch.");
            Capture("AfterWarmup");
            var outputs = new int[4];
            for (int i = 0; i < outputs.Length; i++) outputs[i] = kernel?.Invoke(count, kind) ?? 0;
            Capture("AfterWork");
            if (outputs.Any(value => value != (kernel is null ? 0 : expected))) throw new Exception("Memory output mismatch.");
            return new { Export = "append", Count = count, Kind = kind, Warmups = 3, Outputs = outputs, Snapshots = snapshots };
        }
        finally { if (module != 0) NativeLibrary.Free(module); }

        void Capture(string stage)
        {
            process.Refresh();
            snapshots.Add(new(stage, process.WorkingSet64, process.PeakWorkingSet64, process.PrivateMemorySize64));
        }
    }
}
