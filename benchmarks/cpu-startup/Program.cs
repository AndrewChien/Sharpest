using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sharpest.Compiler;

if (args.Length < 3) throw new ArgumentException("build|check|costs|startup root implementation [index output]");
string mode = args[0], root = Path.GetFullPath(args[1]), implementation = args[2];
string native = Path.Combine(root, "native", implementation);
string compiler = typeof(Compilation).Assembly.Location;
var metadata = new Dictionary<string, object?>
{
    ["PrimaryBaseline"] = "Rust", ["FullAcceptance"] = false, ["Mode"] = mode, ["Implementation"] = implementation,
    ["PID"] = Environment.ProcessId, ["RecordedAt"] = DateTimeOffset.Now.ToString("o"),
    ["ProcessStartUtc"] = Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["HostSHA256"] = Hash(typeof(StartupProbe).Assembly.Location), ["CompilerSHA256"] = Hash(compiler),
    ["HostRuntime"] = RuntimeInformation.FrameworkDescription, ["StopwatchFrequency"] = Stopwatch.Frequency,
    ["TieredCompilation"] = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"] = Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),
    ["ServerGC"] = System.Runtime.GCSettings.IsServerGC
};
if (mode == "build")
{
    var builds = new List<object>();
    var toolchain = NativeToolchain.Discover();
    foreach (bool optimize in new[] { false, true })
    {
        string level = optimize ? "O2" : "O0", directory = Path.Combine(native, level);
        Directory.CreateDirectory(directory);
        foreach (string fixture in new[] { "scalar", "copy", "append", "fill" })
        {
            string sourcePath = fixture switch
            {
                "append" => "benchmarks/strings/AppendKernels.sp", "fill" => "benchmarks/memory-primitives/Kernels.sp",
                _ => "benchmarks/cpu-startup/" + (fixture == "scalar" ? "Scalar.sp" : "Copy.sp")
            };
            string source = File.ReadAllText(Path.Combine(root, "sources", sourcePath));
            NativeExport[] exports = fixture switch
            {
                "append" => new[] { "append", "concat_loop", "self_append", "dynamic_append" }.Zip(
                    new[] { "Append", "ConcatLoop", "SelfAppend", "DynamicAppend" }, (name, method) => new NativeExport(name, "Sharpest.StringBench.AppendKernels." + method)).ToArray(),
                "fill" => [new("source_fill", "Sharpest.MemoryBench.Kernels.Fill")], _ => [new("run", "Program.Run")]
            };
            var compilation = Compilation.CreateLibrary(new SourceFile(fixture + ".sp", source));
            var start = Stopwatch.GetTimestamp();
            var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory, fixture + ".dll"), exports, optimize);
            long ticks = Stopwatch.GetTimestamp() - start;
            SaveArtifacts(build.LibraryPath);
            builds.Add(new { Fixture = fixture, Level = level, Kind = "DLL", ElapsedTicks = ticks, BinarySHA256 = Hash(build.LibraryPath),
                ObjectSHA256 = Hash(build.ObjectPath), Bytes = new FileInfo(build.LibraryPath).Length });
            // The companion supplies a symbol map only. Observations use the production DLL and independently verify identical code/data RVAs.
            if (fixture is "copy" or "append" || fixture == "fill" && optimize)
            {
                string companion = Path.Combine(directory, fixture + "-symbols.dll");
                var link = new List<string> { "/nologo", "/machine:x64", "/dll", "/nodefaultlib", "/opt:ref", "/opt:icf", "/Brepro",
                    $"/out:{companion}", $"/map:{Path.ChangeExtension(companion, ".map")}", build.ObjectPath,
                    toolchain.Kernel32Path, toolchain.RuntimeLibraryPath!, Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib") };
                if (implementation == "Production")
                {
                    link.Add("/entry:sharpest_dll_entry");
                    link.Add(Path.ChangeExtension(build.ObjectPath, ".startup.obj"));
                }
                else link.Add("/noentry");
                link.AddRange(exports.Select(e => $"/export:{e.Name}=sharpest_export_{e.Name}"));
                link.AddRange(["/export:isa=__isa_available,DATA", "/export:favor=__favor,DATA"]);
                var result = await ProcessRunner.RunAsync(toolchain.LinkerPath, link);
                if (result.ExitCode != 0) throw new Exception(result.StandardOutput + result.StandardError);
            }
            if (fixture is "scalar" or "copy")
            {
                start = Stopwatch.GetTimestamp();
                var exe = await NativeBuild.BuildAsync(Compilation.Create(new SourceFile(fixture + ".sp", source)), Path.Combine(directory, fixture + ".exe"), optimize);
                ticks = Stopwatch.GetTimestamp() - start;
                SaveArtifacts(exe.ExecutablePath);
                var result = await ProcessRunner.RunAsync(exe.ExecutablePath, []);
                if (result.ExitCode != 0) throw new Exception("EXE output mismatch.");
                builds.Add(new { Fixture = fixture, Level = level, Kind = "EXE", ElapsedTicks = ticks, BinarySHA256 = Hash(exe.ExecutablePath),
                    ObjectSHA256 = Hash(exe.ObjectPath), Bytes = new FileInfo(exe.ExecutablePath).Length });
            }
        }
    }
    metadata["Builds"] = builds;
    metadata["Tools"] = new[] { toolchain.LinkerPath, toolchain.RuntimeLibraryPath!,
        Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib"), toolchain.Kernel32Path }
        .Select(path => new { Path = path, SHA256 = Hash(path) }).ToArray();
}
else if (mode == "check")
{
    var observations = new List<object>();
    foreach (string level in new[] { "O0", "O2" })
    {
        string binary = Path.Combine(native, level, "append.dll");
        nint module = NativeLibrary.Load(binary);
        try
        {
            var before = State(module, Path.Combine(native, level, "append-symbols.map"));
            var outputs = StringAppendProbe.Run(binary, implementation);
            var after = State(module, Path.Combine(native, level, "append-symbols.map"));
            observations.Add(new { Level = level, BinarySHA256 = Hash(binary), Before = before, After = after, Outputs = outputs });
        }
        finally { NativeLibrary.Free(module); }
    }
    metadata["Observations"] = observations;
}
else
{
    int index = int.Parse(args[3]);
    metadata["ProcessIndex"] = index;
    if (mode == "costs")
    {
        metadata["WarmupsPerCase"] = 10;
        metadata["SamplesPerCase"] = 15;
        string binary = implementation == "Rust" ? Path.Combine(root, "native/Rust/rust.dll") : Path.Combine(native, "O2/append.dll");
        string host = Path.Combine(root, "timing-host/Host.dll");
        metadata["BinarySHA256"] = Hash(binary);
        metadata["TimingHostSHA256"] = Hash(host);
        metadata["Samples"] = Assembly.LoadFrom(host).GetType("AppendMeasure")!.GetMethod("Timing")!.Invoke(null, [binary, index]);
    }
    else if (mode == "startup")
    {
        metadata["WarmupsPerFixture"] = 3;
        metadata["SamplesPerFixture"] = 32;
        var rows = new List<object>();
        foreach (string fixture in new[] { "scalar", "copy" })
        {
            string binary = Path.Combine(native, "O2", fixture + ".dll");
            string exe = Path.ChangeExtension(binary, ".exe");
            for (int sample = -3; sample < 32; sample++)
            {
                long start = Stopwatch.GetTimestamp();
                nint module = NativeLibrary.Load(binary);
                long loaded = Stopwatch.GetTimestamp() - start;
                try
                {
                    var kernel = Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module, "run"));
                    start = Stopwatch.GetTimestamp();
                    int actual = kernel(0);
                    long called = Stopwatch.GetTimestamp() - start;
                    if (actual != (fixture == "scalar" ? 1 : 0)) throw new Exception("First export mismatch.");
                    var state = fixture == "copy" ? State(module, Path.Combine(native, "O2/copy-symbols.map")) : null;
                    start = Stopwatch.GetTimestamp();
                    var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                    using var child = Process.Start(info) ?? throw new Exception("Cannot start native EXE.");
                    string childStarted = child.StartTime.ToUniversalTime().ToString("o");
                    child.WaitForExit();
                    long processTicks = Stopwatch.GetTimestamp() - start;
                    if (child.ExitCode != 0) throw new Exception("Native startup output mismatch.");
                    if (sample >= 0) rows.Add(new { Fixture = fixture, Index = sample, DllSHA256 = Hash(binary), ExeSHA256 = Hash(exe),
                        LoadTicks = loaded, FirstCallTicks = called, Actual = actual, State = state, ExeTicks = processTicks,
                        ChildPID = child.Id, ChildStartUtc = childStarted, ExitCode = child.ExitCode });
                }
                finally { NativeLibrary.Free(module); }
            }
        }
        metadata["Samples"] = rows;
    }
    else throw new ArgumentException("Unknown mode.");
}
metadata["CompletedAt"] = DateTimeOffset.Now.ToString("o");
string output = mode is "build" or "check" ? Path.Combine(root, mode + "-" + implementation + ".json.gz") : args[4];
using var file = new FileStream(output, FileMode.CreateNew);
using var gzip = new GZipStream(file, CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip, metadata);

static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
static void SaveArtifacts(string binary)
{
    foreach (string suffix in new[] { ".obj", ".ll", ".codegen.ll", ".startup.obj", ".startup.ll", ".startup.codegen.ll" })
    {
        string source = Path.ChangeExtension(binary, suffix);
        if (File.Exists(source)) File.Copy(source, binary + suffix, overwrite: true);
    }
}
static object State(nint module, string map)
{
    string mapping = File.ReadAllText(map);
    long Address(string name) => Convert.ToInt64(Regex.Match(mapping, @"\b" + name + @"\s+([0-9A-Fa-f]{16})").Groups[1].Value, 16) - 0x180000000;
    return new { IsaAvailable = Marshal.ReadInt32(module + (nint)Address("__isa_available")), Favor = Marshal.ReadInt32(module + (nint)Address("__favor")) };
}
static class StartupProbe { }
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Run(int count);
