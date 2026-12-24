using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.Compiler;
using Sharpest.MemoryPrimitives;

if (args.Length < 2) throw new ArgumentException("build directory | costs directory implementation index output | check directory strings|O0|O2 Default|Initialized output");
string mode = args[0], root = Path.GetFullPath(args[1]);
if (mode == "build")
{
    var toolchain = NativeToolchain.Discover();
    var links = new List<object>();
    Directory.CreateDirectory(Path.Combine(root, "native"));
    await Link(Path.Combine(root, "baseline/sharpest.obj"), "diagnostic", true);
    foreach (bool optimize in new[] { false, true })
    {
        string name = optimize ? "O2" : "O0", path = Path.Combine(root, "native", name + ".obj");
        NativeLlvm.EmitObject(await File.ReadAllTextAsync(Path.Combine(root, "sources/benchmarks/memory-primitives/intrinsics.ll")),
            path, optimize, codegenIrPath: Path.ChangeExtension(path, ".codegen.ll"));
        await Link(path, name, false);
    }
    await File.WriteAllTextAsync(Path.Combine(root, "build.json"), JsonSerializer.Serialize(new
    {
        Links = links,
        Tools = new[] { toolchain.LinkerPath, toolchain.RuntimeLibraryPath!,
            Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib"), toolchain.Kernel32Path }
            .Select(path => new { Path = path, SHA256 = Hash(path), Bytes = new FileInfo(path).Length })
    }, new JsonSerializerOptions { WriteIndented = true }));
    return;

    async Task Link(string objectPath, string name, bool strings)
    {
        string path = Path.Combine(root, "native", name + ".dll");
        var arguments = new List<string> { "/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", "/opt:ref", "/opt:icf", "/Brepro",
            $"/out:{path}", $"/map:{Path.ChangeExtension(path, ".map")}", objectPath, toolchain.Kernel32Path, toolchain.RuntimeLibraryPath!,
            Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib"),
            "/export:cpu_init=__isa_available_init", "/export:isa_available=__isa_available,DATA", "/export:isa_enabled=__isa_enabled,DATA",
            "/export:isa_inverted=__isa_inverted,DATA", "/export:favor=__favor,DATA" };
        arguments.AddRange(strings
            ? new[] { "append", "concat_loop", "self_append", "dynamic_append" }.Select(n => $"/export:{n}=sharpest_export_{n}")
            : new[] { "/export:fill", "/export:copy", "/export:move" });
        var result = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        if (result.ExitCode != 0) throw new Exception(result.StandardOutput + result.StandardError);
        links.Add(new { Name = name, Arguments = arguments, ObjectSHA256 = Hash(objectPath), BinarySHA256 = Hash(path), result.StandardOutput });
    }
}
if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
    throw new PlatformNotSupportedException("Windows x64 required.");
string implementation = mode == "costs" ? args[2] : args[3];
int index = mode == "costs" ? int.Parse(args[3]) : -1;
string output = args[4], fixture = mode == "costs" ? "strings" : args[2];
if (File.Exists(output)) throw new IOException("Evidence already exists.");
string binary = implementation switch
{
    "Frozen" => Path.Combine(root, "baseline/sharpest.dll"),
    "Rust" => Path.Combine(root, "baseline/rust.dll"),
    "Default" or "Initialized" => Path.Combine(root, "native", fixture == "strings" ? "diagnostic.dll" : fixture + ".dll"),
    _ => throw new ArgumentException("Unknown implementation.")
};
var metadata = new Dictionary<string, object?>
{
    ["PrimaryBaseline"] = "Rust", ["FullAcceptance"] = false, ["CompilerChanged"] = false,
    ["Mode"] = mode, ["Fixture"] = fixture, ["Implementation"] = implementation, ["ProcessIndex"] = index,
    ["PID"] = Environment.ProcessId, ["RecordedAt"] = DateTimeOffset.Now.ToString("o"),
    ["BinarySHA256"] = Hash(binary), ["HostSHA256"] = Hash(typeof(Dispatch).Assembly.Location),
    ["HostRuntime"] = RuntimeInformation.FrameworkDescription, ["HostArchitecture"] = "X64",
    ["ServerGC"] = System.Runtime.GCSettings.IsServerGC,
    ["TieredCompilation"] = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"] = Environment.GetEnvironmentVariable("DOTNET_TieredPGO")
};
nint module = NativeLibrary.Load(binary);
try
{
    bool diagnostic = implementation is "Default" or "Initialized";
    var before = diagnostic ? Dispatch.Read(module) : null;
    metadata["Before"] = before;
    metadata["InitReturn"] = implementation == "Initialized" ? Dispatch.Initialize(module) : null;
    var after = diagnostic ? Dispatch.Read(module) : null;
    metadata["After"] = after;
    if (mode == "costs")
    {
        // Invoke the frozen, already validated timing loop without running its top-level entry point.
        string timingHost = Path.Combine(root, "timing-host/Host.dll");
        metadata["TimingHostSHA256"] = Hash(timingHost);
        metadata["StopwatchFrequency"] = Stopwatch.Frequency;
        metadata["WarmupsPerCase"] = 10;
        metadata["SamplesPerCase"] = 15;
        metadata["Samples"] = Assembly.LoadFrom(timingHost).GetType("AppendMeasure")!.GetMethod("Timing")!
            .Invoke(null, [binary, index]);
    }
    else if (mode == "check")
        metadata["Observation"] = fixture == "strings" ? StringAppendProbe.Run(binary, implementation) : Probe.Run(binary);
    else throw new ArgumentException("Unknown mode.");
    metadata["Final"] = diagnostic ? Dispatch.Read(module) : null;
    if (diagnostic && Dispatch.Read(module) != after) throw new Exception("Dispatch changed during work.");
}
finally { NativeLibrary.Free(module); }
metadata["CompletedAt"] = DateTimeOffset.Now.ToString("o");
using var file = new FileStream(output, FileMode.CreateNew);
using var gzip = new GZipStream(file, CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip, metadata);

static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

static class Dispatch
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Init();
    public sealed record State(int IsaAvailable, int IsaEnabled, ulong IsaInverted, int Favor);
    public static State Read(nint module) => new(
        Marshal.ReadInt32(NativeLibrary.GetExport(module, "isa_available")),
        Marshal.ReadInt32(NativeLibrary.GetExport(module, "isa_enabled")),
        unchecked((ulong)Marshal.ReadInt64(NativeLibrary.GetExport(module, "isa_inverted"))),
        Marshal.ReadInt32(NativeLibrary.GetExport(module, "favor")));
    public static int Initialize(nint module) => Marshal.GetDelegateForFunctionPointer<Init>(NativeLibrary.GetExport(module, "cpu_init"))();
}
