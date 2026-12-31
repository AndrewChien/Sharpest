using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeObjectCacheTests
{
    private const string Source = "static class Program { public static int Read(int value)=>value+1; static int Main()=>Read(22); }";
    private const string Ir = "target triple = \"x86_64-pc-windows-msvc\"\ndefine i32 @read(){ret i32 7}";

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Cached_builds_preserve_objects_snapshots_and_executable_behavior(bool optimize, bool library)
    {
        const string dataSource = """
            using System;
            static class Program {
                public static int Read(int value) { ReadOnlySpan<int> data=[9,1,7]; return value+data[value%3]; }
                static int Main()=>Read(22);
            }
            """;
        using var directory = new TestDirectory();
        var cache = new NativeObjectCache(Path.Combine(directory.Path, "cache"));
        var paths = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var timings = new BuildTimings();
            SourceFile[] sources = [new("main.sp", dataSource)];
            var compilation = library ? Compilation.CreateLibraryWithTimings(timings, sources) : Compilation.CreateWithTimings(timings, sources);
            var path = Path.Combine(directory.Path, index.ToString(), library ? "program.dll" : "program.exe");
            if (library)
            {
                await NativeBuild.BuildLibraryAsync(compilation, path, [new("read", "Program.Read")], optimize, cache: index == 0 ? null : cache);
                var module = NativeLibrary.Load(path);
                try { Assert.Equal(23, Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(module, "read"))(22)); }
                finally { NativeLibrary.Free(module); }
            }
            else
            {
                await NativeBuild.BuildAsync(compilation, path, optimize, cache: index == 0 ? null : cache);
                Assert.Equal(23, (await ProcessRunner.RunAsync(path, [])).ExitCode);
            }
            paths.Add(path);
            Assert.Contains(timings.Entries, e => e.Phase == "analysis.ownership");
            Assert.Contains(timings.Entries, e => e.Phase == "native.link");
            Assert.Equal(index != 2, timings.Entries.Any(e => e.Phase == "llvm.object"));
            Assert.Equal(index != 2, timings.Entries.Any(e => e.Phase == "llvm.function-sections"));
            Assert.Equal(index != 2, timings.Entries.Any(e => e.Phase == "llvm.data-sections"));
            Assert.Equal(index == 1, timings.Cache.Stored);
            Assert.Equal(index == 2 ? 1 : 0, timings.Cache.Hits);
        }
        foreach (var extension in new[] { library ? ".dll" : ".exe", ".obj", ".ll", ".codegen.ll" })
        {
            var expected = await File.ReadAllBytesAsync(Path.ChangeExtension(paths[0], extension));
            foreach (var path in paths.Skip(1)) Assert.Equal(expected, await File.ReadAllBytesAsync(Path.ChangeExtension(path, extension)));
        }
    }

    [WindowsTheory]
    [InlineData("manifest")]
    [InlineData("version")]
    [InlineData("key")]
    [InlineData("object")]
    [InlineData("snapshot")]
    [InlineData("missing-object")]
    [InlineData("missing-snapshot")]
    [InlineData("missing-manifest")]
    [InlineData("locked-manifest")]
    public void Damaged_or_unreadable_entries_rebuild_and_repair(string damage)
    {
        using var directory = new TestDirectory();
        var cache = new NativeObjectCache(Path.Combine(directory.Path, "cache"));
        var output = Path.Combine(directory.Path, "output.obj");
        var snapshot = Path.Combine(directory.Path, "output.ll");
        NativeLlvm.EmitObject(Ir, output, true, codegenIrPath: snapshot, cache: cache);
        var expected = File.ReadAllBytes(output);
        var expectedSnapshot = File.ReadAllBytes(snapshot);
        var prefix = Path.Combine(cache.DirectoryPath, cache.Report.Key!);
        var target = prefix + (damage.Contains("object") ? ".obj" : damage.Contains("snapshot") ? ".codegen.ll" : ".entry");
        FileStream? held = null;
        if (damage.StartsWith("missing")) File.Delete(target);
        else if (damage == "locked-manifest") held = new(target, FileMode.Open, FileAccess.Read, FileShare.None);
        else if (damage is "version" or "key")
        {
            var entry = File.ReadAllBytes(target);
            entry[damage == "version" ? 0 : 4] ^= 1;
            File.WriteAllBytes(target, entry);
        }
        else File.WriteAllText(target, "corrupted");
        try
        {
            NativeLlvm.EmitObject(Ir, output, true, codegenIrPath: snapshot, cache: cache);
            Assert.Equal(0, cache.Report.Hits);
            Assert.Equal(1, cache.Report.Misses);
            Assert.Equal(damage == "locked-manifest" ? "io-error" : null, cache.Report.StoreFailure);
            Assert.Equal(damage == "missing-manifest" ? "not-found" : damage.StartsWith("missing") || damage == "locked-manifest" ? "unavailable" : "corrupt", cache.Report.Reason);
            Assert.Equal(expected, File.ReadAllBytes(output));
            Assert.Equal(expectedSnapshot, File.ReadAllBytes(snapshot));
        }
        finally { held?.Dispose(); }
        NativeLlvm.EmitObject(Ir, output, true, cache: cache);
        Assert.Equal("hit", cache.Report.Reason);
        Assert.DoesNotContain(Directory.GetFiles(cache.DirectoryPath), p => Path.GetFileName(p).Count(c => c == '.') > 1 && !p.EndsWith(".codegen.ll"));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cache_storage_failure_does_not_hide_output_failure(bool hit)
    {
        using var directory = new TestDirectory();
        var cache = new NativeObjectCache(Path.Combine(directory.Path, "cache"));
        var output = Path.Combine(directory.Path, "output.obj");
        NativeLlvm.EmitObject(Ir, output, false, cache: cache);
        if (!hit)
        {
            // A file in place of the cache directory is persistently unwritable.
            cache = new NativeObjectCache(Path.Combine(directory.Path, "unwritable-cache"));
            File.WriteAllText(cache.DirectoryPath, "blocked");
        }
        NativeLlvm.EmitObject(Ir, output, false, cache: cache);
        Assert.Equal(hit, cache.Report.Hits == 1);
        Assert.Equal(hit ? null : "io-error", cache.Report.StoreFailure);
        Assert.True(new FileInfo(output).Length > 0);
        // Both clean code generation and restoring cached bytes must fail on an invalid output.
        if (hit) Assert.Throws<UnauthorizedAccessException>(() => NativeLlvm.EmitObject(Ir, directory.Path, false, cache: cache));
        else Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(Ir, directory.Path, false, cache: cache));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Independent_builds_can_publish_the_same_entry_concurrently(bool optimize)
    {
        using var directory = new TestDirectory();
        var cachePath = Path.Combine(directory.Path, "cache");
        var reports = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(() =>
        {
            var cache = new NativeObjectCache(cachePath);
            var output = Path.Combine(directory.Path, index + ".obj");
            NativeLlvm.EmitObject(Ir, output, optimize, cache: cache);
            return cache.Report;
        })));
        Assert.All(reports, report => Assert.True(report.Hits == 1 || report.Misses == 1));
        var final = new NativeObjectCache(cachePath);
        var path = Path.Combine(directory.Path, "final.obj");
        NativeLlvm.EmitObject(Ir, path, optimize, cache: final);
        Assert.Equal("hit", final.Report.Reason);
        foreach (var index in Enumerable.Range(0, 4)) Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(Path.Combine(directory.Path, index + ".obj")));
    }

    [Fact]
    public void Key_uses_every_codegen_input_and_actual_tool_contents()
    {
        using var directory = new TestDirectory();
        var compiler = Path.Combine(directory.Path, "compiler");
        var llvm = Path.Combine(directory.Path, "llvm");
        File.WriteAllText(compiler, "compiler");
        File.WriteAllText(llvm, "LLVM-one");
        var module = Guid.NewGuid();
        string Key(string ir = Ir, bool optimize = true, string cpu = "x86-64", string features = "", string? passes = null, Guid? id = null) =>
            NativeObjectCache.ComputeKey(ir, optimize, cpu, features, passes, compiler, id ?? module, llvm);
        var baseline = Key();
        Assert.Equal(baseline, Key());
        Assert.NotEqual(baseline, Key(ir: Ir + "\n"));
        Assert.NotEqual(baseline, Key(optimize: false));
        Assert.NotEqual(baseline, Key(cpu: "haswell"));
        Assert.NotEqual(baseline, Key(features: "+avx2"));
        Assert.NotEqual(baseline, Key(passes: "default<O2>"));
        Assert.NotEqual(baseline, Key(id: Guid.NewGuid()));
        foreach (var file in new[] { compiler, llvm })
        {
            var previous = File.ReadAllBytes(file);
            var modified = previous.ToArray();
            modified[^1] ^= 1;
            var timestamp = File.GetLastWriteTimeUtc(file);
            File.WriteAllBytes(file, modified);
            File.SetLastWriteTimeUtc(file, timestamp);
            Assert.NotEqual(baseline, Key());
            File.WriteAllBytes(file, previous);
            Assert.Equal(baseline, Key());
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cache_cannot_skip_ir_verification_or_language_layout_checks(bool optimize)
    {
        using var directory = new TestDirectory();
        var compilation = Compilation.Create(new SourceFile("main.sp", "struct Value {public bool Flag;public int Number;} static class Program{static int Main(){Value v=new(){Number=3};return v.Number;}}"));
        var cache = new NativeObjectCache(Path.Combine(directory.Path, "cache"));
        var output = Path.Combine(directory.Path, "output.obj");
        var ir = compilation.EmitLlvm();
        NativeLlvm.EmitObject(ir, output, optimize, cache: cache);
        var layout = compilation.Lir!.Types.OfType<NamedTypeSymbol>().Single(t => t.Name == "Value");
        // A different language-side layout must be checked even when the IR key already exists.
        var badIr = ir.Replace("%t0 = type { i1, i32 }", "%t0 = type <{ i1, i32 }>");
        NativeLlvm.EmitObject(badIr, output, optimize, cache: cache);
        Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(badIr, output, optimize, [layout], cache: cache));
        Assert.Equal("not-reached", cache.Report.Reason);
        Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject("invalid llvm", output, optimize, cache: cache));
        Assert.Equal("not-reached", cache.Report.Reason);
    }

    [WindowsTheory]
    [InlineData("body")]
    [InlineData("layout")]
    [InlineData("signature")]
    [InlineData("ownership")]
    [InlineData("assignment")]
    [InlineData("borrow")]
    public async Task Cli_rechecks_all_sources_before_reusing_an_object(string change)
    {
        using var directory = new TestDirectory();
        var main = Path.Combine(directory.Path, "main.sp");
        var dependency = Path.Combine(directory.Path, "dependency.sp");
        var report = Path.Combine(directory.Path, "trace.json");
        var cache = Path.Combine(directory.Path, "cache");
        await File.WriteAllTextAsync(main, "static class Program {static int Main()=>Dependency.Read(22);}");
        await File.WriteAllTextAsync(dependency, "static class Dependency {public static int Read(int value)=>value+1;}");
        string[] args = ["run", main, dependency, "--cache-dir", cache, "--timings", report, "-o", Path.Combine(directory.Path, "program.exe")];
        var initial = await RunAsync(args);
        Assert.Equal(23, initial.ExitCode);
        Assert.Contains("native-object-cache: not-found; hits=0; misses=1; stored=True; store-failure=none", initial.StandardOutput);
        var previous = await ReportAsync(report);
        var repeated = await RunAsync(args);
        Assert.Equal(23, repeated.ExitCode);
        Assert.Contains("native-object-cache: hit; hits=1; misses=0; stored=False; store-failure=none", repeated.StandardOutput);
        Assert.Equal("hit", (await ReportAsync(report)).Reason);
        var replacement = change switch
        {
            "body" => "static class Dependency {public static int Read(int value)=>value+2;}",
            "layout" => "struct Pair {public int Value;} static class Dependency {public static int Read(int value){Pair pair=new(){Value=value};return pair.Value+1;}}",
            "signature" => "static class Dependency {public static int Read(bool value)=>23;}",
            "ownership" => "class Item {public int Value;} static class Dependency {public static int Read(int value){Item a=new();Item b=a;return a.Value+b.Value;}}",
            "assignment" => "static class Dependency {public static int Read(int value){int unassigned;return unassigned;}}",
            _ => "static class Dependency {public static int Read(int value){int x=1;ref int a=ref x;x=2;return a;}}"
        };
        await File.WriteAllTextAsync(dependency, replacement);
        var changed = await RunAsync(args);
        var state = await ReportAsync(report);
        if (change is "body" or "layout")
        {
            Assert.Equal(change == "body" ? 24 : 23, changed.ExitCode);
            Assert.Equal("not-found", state.Reason);
            Assert.NotEqual(previous.Key, state.Key);
        }
        else
        {
            Assert.Equal(1, changed.ExitCode);
            Assert.Contains("error ", changed.StandardError);
            Assert.Equal("not-reached", state.Reason);
            Assert.Equal(0, state.Hits + state.Misses);
        }
    }

    [WindowsTheory]
    [InlineData("cpu")]
    [InlineData("features")]
    [InlineData("passes")]
    [InlineData("profile")]
    public async Task Cli_environment_and_profile_changes_miss_independently(string change)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "main.sp");
        await File.WriteAllTextAsync(source, Source);
        var report = Path.Combine(directory.Path, "trace.json");
        string[] args = ["build", source, "--profile", "release", "--cache-dir", Path.Combine(directory.Path, "cache"), "--timings", report, "-o", Path.Combine(directory.Path, "program.exe")];
        Assert.Equal(0, (await RunAsync(args)).ExitCode);
        var first = await ReportAsync(report);
        var environment = new Dictionary<string, string?>();
        if (change == "profile") args[3] = "dev";
        else environment[change switch { "cpu" => "SHARPEST_TARGET_CPU", "features" => "SHARPEST_TARGET_FEATURES", _ => "SHARPEST_LLVM_PASSES" }] = change switch { "cpu" => "generic", "features" => "+sse2", _ => "default<O2>" };
        Assert.Equal(0, (await RunAsync(args, environment)).ExitCode);
        var second = await ReportAsync(report);
        Assert.Equal("not-found", second.Reason);
        Assert.NotEqual(first.Key, second.Key);
        Assert.Equal(0, (await RunAsync(args, environment)).ExitCode);
        Assert.Equal("hit", (await ReportAsync(report)).Reason);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("option")]
    [InlineData("duplicate")]
    [InlineData("check")]
    public async Task Cli_rejects_invalid_cache_options(string kind)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "main.sp");
        await File.WriteAllTextAsync(source, Source);
        string[] args = kind switch
        {
            "missing" => ["build", source, "--cache-dir"],
            "option" => ["build", source, "--cache-dir", "--profile", "release"],
            "duplicate" => ["build", source, "--cache-dir", directory.Path, "--cache-dir", directory.Path],
            _ => ["check", source, "--cache-dir", directory.Path]
        };
        var result = await RunAsync(args);
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("--cache-dir", result.StandardError);
    }

    private static async Task<NativeObjectCacheReport> ReportAsync(string path)
    {
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(2, json.RootElement.GetProperty("SchemaVersion").GetInt32());
        return json.RootElement.GetProperty("Cache").Deserialize<NativeObjectCacheReport>()!;
    }

    private static async Task<ProcessResult> RunAsync(string[] args, Dictionary<string, string?>? environment = null)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "sharpest.dll"));
        foreach (var arg in args) start.ArgumentList.Add(arg);
        // Do not mutate the test runner's environment or contaminate parallel native tests.
        foreach (var name in new[] { "SHARPEST_TARGET_CPU", "SHARPEST_TARGET_FEATURES", "SHARPEST_LLVM_PASSES" }) start.Environment.Remove(name);
        if (environment is not null) foreach (var (name, value) in environment) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        return new(process.ExitCode, await stdout, await stderr);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(int value);
}
