using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sharpest.Benchmarks;

if (args.Length != 4) throw new ArgumentException("Host <suite.json> <native-directory> <process-index> <result.json>");
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, WriteIndented = true };
var suite = JsonSerializer.Deserialize<Suite>(File.ReadAllText(args[0]), jsonOptions)!;
var processIndex = int.Parse(args[2]);
var random = new Random(suite.Seed + processIndex * 104729);
var implementations = new List<Implementation>
{
    new("JIT", Kernels.Integer, Kernels.Struct)
};
// Keep native runtimes loaded until process exit. NativeAOT does not support unloading.
foreach (var (name, filename) in new[] { ("Sharpest", "sharpest.dll"), ("NativeAOT", "NativeAot.dll"), ("Rust", "rust.dll") })
{
    var handle = NativeLibrary.Load(Path.GetFullPath(Path.Combine(args[1], filename)));
    var integer = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, "integer"));
    var structs = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, "structs"));
    implementations.Add(new(name, integer.Invoke, structs.Invoke));
}

// Different arithmetic and a flat state representation form an independent output oracle.
foreach (var item in suite.Cases)
foreach (var rounds in new[] { 0, 1, 31, 32, 33, 257 })
foreach (var seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue })
foreach (var implementation in implementations)
    Validate(implementation.Get(item.Name)(rounds, seed), Oracle(item.Name, rounds, seed), implementation.Name, item.Name);

var inputs = new List<Input>();
for (var block = 0; block < suite.SamplesPerCasePerProcess; block++)
foreach (var item in suite.Cases)
{
    var seed = random.Next(int.MinValue, int.MaxValue);
    inputs.Add(new(block, item.Name, item.Rounds, seed, Oracle(item.Name, item.Rounds, seed)));
}
var warmupJobs = (from implementation in implementations from item in suite.Cases select (implementation, item)).ToArray();
random.Shuffle(warmupJobs);
foreach (var (implementation, item) in warmupJobs)
{
    var kernel = implementation.Get(item.Name);
    for (var i = 0; i < suite.WarmupCallsPerCase; i++) kernel(item.Rounds, suite.Seed + i);
}
// Give background tiered JIT compilation time to finish, then exercise final code again.
Thread.Sleep(300);
foreach (var (implementation, item) in warmupJobs)
    for (var i = 0; i < 8; i++) implementation.Get(item.Name)(item.Rounds, suite.Seed + i);

var samples = new List<Sample>();
foreach (var block in inputs.GroupBy(input => input.Block))
{
    var jobs = (from input in block from implementation in implementations select (input, implementation)).ToArray();
    random.Shuffle(jobs);
    for (var order = 0; order < jobs.Length; order++)
    {
        var (input, implementation) = jobs[order];
        var kernel = implementation.Get(input.Case);
        // These counters belong to the hosting JIT runtime, not NativeAOT's separate runtime.
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var gen0 = GC.CollectionCount(0);
        var gen1 = GC.CollectionCount(1);
        var gen2 = GC.CollectionCount(2);
        var start = Stopwatch.GetTimestamp();
        var actual = kernel(input.Rounds, input.Seed);
        var elapsed = Stopwatch.GetTimestamp() - start;
        var delta = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        var counts = new[] { GC.CollectionCount(0) - gen0, GC.CollectionCount(1) - gen1, GC.CollectionCount(2) - gen2 };
        Validate(actual, input.Expected, implementation.Name, input.Case);
        samples.Add(new(implementation.Name, input.Case, input.Block, order, input.Rounds, input.Seed,
            actual, elapsed, elapsed * 1000.0 / Stopwatch.Frequency, delta, counts));
    }
}
var report = new
{
    Suite = suite.Id, ProcessIndex = processIndex, RecordedAt = DateTimeOffset.Now,
    Runtime = RuntimeInformation.FrameworkDescription, RuntimeVersion = Environment.Version.ToString(),
    OS = RuntimeInformation.OSDescription, Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    Stopwatch.Frequency, Stopwatch.IsHighResolution, GCSettings = new { System.Runtime.GCSettings.IsServerGC, System.Runtime.GCSettings.LatencyMode },
    RuntimeEnvironment = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
        .Where(e => e.Key.ToString()!.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ||
                    e.Key.ToString()!.StartsWith("COMPlus_", StringComparison.OrdinalIgnoreCase))
        .ToDictionary(e => e.Key.ToString()!, e => e.Value?.ToString()),
    WarmupCallsPerCase = suite.WarmupCallsPerCase + 8,
    Notes = new[]
    {
        "Elapsed time covers one kernel call after warmup; it excludes startup, loading, oracle validation and counters.",
        "Native calls include a managed-to-native delegate transition; kernels batch millions of iterations.",
        "Host allocation/collection counters describe only the hosting JIT runtime. NativeAOT counters and native allocation are not measured.",
        "All implementations share a JIT host process; total process memory cannot compare their independent footprints.",
        "No heap allocation workload, real application or final performance acceptance claim is covered."
    },
    Samples = samples
};
File.WriteAllText(args[3], JsonSerializer.Serialize(report, jsonOptions));
Console.WriteLine($"Process {processIndex}: {samples.Count} validated samples, {RuntimeInformation.FrameworkDescription}.");

static void Validate(int actual, int expected, string implementation, string name)
{
    if (actual != expected) throw new InvalidOperationException($"{implementation}/{name}: {actual}, expected {expected}.");
}

static int Oracle(string name, int rounds, int seed)
{
    if (name == "integer")
    {
        long value = (seed & 1023) + 1;
        long sum = 0;
        for (var i = 0; i < rounds; i++)
        {
            value = (value * 17 + i % 31) % 1009;
            sum = (sum + value) % 65521;
        }
        return (int)sum;
    }
    if (name != "structs") throw new ArgumentException($"Unknown case: {name}");
    long x = seed & 65535, y = (seed >> 8) & 65535;
    long x2 = x, y2 = y, weight = 7, weight2 = 7, result = 0;
    bool active = true, active2 = true;
    for (long i = 0; i < rounds; i++)
    {
        x = (x + 3 + i % 8) % 65536;
        y = (y + 5 - i % 4) % 65536;
        x2 = (x2 + 11 + (i + 1) % 8) % 65536;
        y2 = (y2 + 5 - (i + 1) % 4) % 65536;
        weight = (weight + 1) % 32;
        weight2 = (weight2 + 1) % 32;
        if (i % 32 == 0) active = !active;
        if ((i + 1) % 32 == 0) active2 = !active2;
        if (active) result = (result + x * weight) % 1073741824;
        if (active2) result = (result ^ y2) & 1073741823;
    }
    return (int)(result ^ y ^ x2);
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Kernel(int rounds, int seed);
sealed record Implementation(string Name, Func<int, int, int> Integer, Func<int, int, int> Structs)
{
    public Func<int, int, int> Get(string name) => name switch
    {
        "integer" => Integer, "structs" => Structs, _ => throw new ArgumentException(name)
    };
}
sealed record Suite(string Id, int Seed, int Processes, int SamplesPerCasePerProcess, int WarmupCallsPerCase, Case[] Cases);
sealed record Case(string Name, int Rounds);
sealed record Input(int Block, string Case, int Rounds, int Seed, int Expected);
sealed record Sample(string Implementation, string Case, int Block, int Order, int Rounds, int Seed,
    int Output, long ElapsedTicks, double ElapsedMs, long HostAllocatedBytes, int[] HostCollections);
