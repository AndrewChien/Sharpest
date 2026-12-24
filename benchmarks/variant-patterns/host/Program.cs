using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 5) throw new ArgumentException("costs|heap|memory|string-costs|string-boundaries binary|- implementation index output");
var (mode, binary, implementation, index, output) = (args[0], args[1], args[2], int.Parse(args[3]), args[4]);
if (File.Exists(output)) throw new IOException("Evidence already exists.");
if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || !OperatingSystem.IsWindows())
    throw new PlatformNotSupportedException("This experiment requires Windows x64.");
var metadata = new Dictionary<string, object?>
{
    ["PrimaryBaseline"] = "Rust", ["FullAcceptance"] = false, ["Mode"] = mode,
    ["Implementation"] = implementation, ["ProcessIndex"] = index, ["PID"] = Environment.ProcessId,
    ["RecordedAt"] = DateTimeOffset.Now.ToString("o"),
    ["BinarySHA256"] = binary == "-" ? null : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary))),
    ["HostRuntime"] = RuntimeInformation.FrameworkDescription, ["HostArchitecture"] = "X64",
    ["ServerGC"] = System.Runtime.GCSettings.IsServerGC,
    ["HostSHA256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(VariantPatternCostMeasure).Assembly.Location))),
    ["TieredCompilation"] = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"] = Environment.GetEnvironmentVariable("DOTNET_TieredPGO")
};
switch (mode)
{
    case "string-boundaries":
        metadata["Observations"] = StringCostProbe.Run(binary);
        break;
    case "string-costs":
        metadata["StopwatchFrequency"] = Stopwatch.Frequency;
        metadata["Warmups"] = 10;
        metadata["SamplesPerCase"] = 15;
        metadata["Samples"] = StringCostMeasure.Run(binary, index);
        break;
    case "costs":
        metadata["StopwatchFrequency"] = Stopwatch.Frequency;
        metadata["Warmups"] = 10;
        metadata["SamplesPerCase"] = 15;
        metadata["Samples"] = VariantPatternCostMeasure.Run(binary, index);
        break;
    case "heap":
        metadata["Observations"] = HeapObservation.Run(binary);
        break;
    case "memory":
        metadata["Observations"] = ProcessMemoryObservation.Run(binary);
        break;
    default: throw new ArgumentException("Unknown measurement mode.");
}
metadata.Add("CompletedAt", DateTimeOffset.Now.ToString("o"));
using var file = new FileStream(output, FileMode.CreateNew);
using var gzip = new GZipStream(file, CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip, metadata);

static class ProcessMemoryObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);
    public sealed record Snapshot(string Stage, long WorkingSet, long PeakWorkingSet, long PrivateBytes);

    public static object Run(string binary)
    {
        using var process = Process.GetCurrentProcess();
        var snapshots = new List<Snapshot>();
        int reference = VariantPatternCostMeasure.Expected("retained", 65536, 7);
        // Compile and exercise observation code before recording the first stage.
        Capture("probe");
        snapshots.Clear();
        Capture("BeforeLoad");
        nint handle = binary == "-" ? 0 : NativeLibrary.Load(binary);
        try
        {
            Kernel? kernel = handle == 0 ? null : Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, "retained"));
            Capture("AfterLoad");
            for (int i = 0; i < 3; i++)
                if ((kernel?.Invoke(65536, 7) ?? 7) != (kernel is null ? 7 : reference))
                    throw new Exception("memory warmup output");
            Capture("AfterWarmup");
            var outputs = new int[4];
            for (int i = 0; i < outputs.Length; i++) outputs[i] = kernel?.Invoke(65536, 7) ?? 7;
            Capture("AfterWork");
            int expected = kernel is null ? 7 : reference;
            if (outputs.Any(x => x != expected)) throw new Exception("memory output");
            return new { Export = "retained", Rounds = 65536, Seed = 7, Warmups = 3, Outputs = outputs, Snapshots = snapshots };
        }
        finally { if (handle != 0) NativeLibrary.Free(handle); }

        void Capture(string stage)
        {
            process.Refresh();
            snapshots.Add(new(stage, process.WorkingSet64, process.PeakWorkingSet64, process.PrivateMemorySize64));
        }
    }
}
