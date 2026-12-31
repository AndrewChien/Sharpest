using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BuildTimingsTests
{
    [Fact]
    public void Compilation_metrics_preserve_ir_and_collect_independent_builds()
    {
        SourceFile[] sources = [new("main.sp", "static class Program { static int Main()=>42; }")];
        var plain = Compilation.Create(sources);
        var first = new BuildTimings();
        var measured = Compilation.CreateWithTimings(first, sources);
        Assert.True(measured.Success);
        Assert.Equal(plain.EmitLlvm(), measured.EmitLlvm());
        Assert.Contains(first.Entries, e => e.Phase == "analysis.ownership");
        Assert.Contains(first.Entries, e => e.Phase == "emit.ir");
        AssertTree(first.Entries);
        var prior = first.Entries.ToArray();
        var second = new BuildTimings();
        Assert.True(Compilation.CreateWithTimings(second, sources).Success);
        Assert.Equal(prior, first.Entries);
        Assert.DoesNotContain(second.Entries, e => e.Phase == "emit.ir");
        AssertTree(second.Entries);
    }

    [Theory]
    [InlineData("static class Program { static int Main()=>; }", false)]
    [InlineData("static class Program { static int Main()=>missing; }", false)]
    [InlineData("class R { public int Value; } static class Program { static int Main(){ R a=new(); R b=a; return a.Value+b.Value; } }", true)]
    public void Rejected_programs_keep_executed_stages_and_close_scopes(string source, bool ownershipReached)
    {
        var timings = new BuildTimings();
        Assert.False(Compilation.CreateWithTimings(timings, new SourceFile("bad.sp", source)).Success);
        Assert.Equal(ownershipReached, timings.Entries.Any(e => e.Phase == "analysis.ownership"));
        Assert.DoesNotContain(timings.Entries, e => e.Phase == "emit.ir");
        using (timings.Measure("after-error")) { }
        Assert.Null(timings.Entries[^1].ParentIndex);
        AssertTree(timings.Entries);
    }

    [Theory]
    [InlineData("check")]
    [InlineData("interpret")]
    [InlineData("emit-llvm")]
    [InlineData("layout")]
    public async Task Cli_timings_are_separate_from_existing_output(string command)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "main.sp");
        var report = Path.Combine(directory.Path, "诊断 results", "trace.json");
        await File.WriteAllTextAsync(source, "struct Pair {public int Value;} static class Program { static int Main()=>42; }");
        var plain = await RunAsync(command, source);
        var measured = await RunAsync(command, source, "--timings", report);
        Assert.Equal(plain, measured);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
        Assert.Equal(2, json.RootElement.GetProperty("SchemaVersion").GetInt32());
        Assert.Equal(command, json.RootElement.GetProperty("Command").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("ExitCode").GetInt32());
        Assert.False(json.RootElement.GetProperty("ProcessStartupIncluded").GetBoolean());
        Assert.False(json.RootElement.GetProperty("Cache").GetProperty("Enabled").GetBoolean());
        Assert.Equal("disabled", json.RootElement.GetProperty("Cache").GetProperty("Reason").GetString());
        var entries = json.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!;
        Assert.Equal("command", entries[0].Phase);
        Assert.Contains(entries, e => e.Phase == "source.read");
        AssertTree(entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cli_failures_still_write_metrics_with_original_exit_code(bool missingFile)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "bad.sp");
        if (!missingFile) await File.WriteAllTextAsync(source, "static class Program { static int Main()=>missing; }");
        var path = Path.Combine(directory.Path, "trace.json");
        var result = await RunAsync("check", source, "--timings", path);
        Assert.Equal(missingFile ? 2 : 1, result.ExitCode);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(result.ExitCode, json.RootElement.GetProperty("ExitCode").GetInt32());
        AssertTree(json.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("option")]
    [InlineData("duplicate")]
    public async Task Cli_rejects_invalid_timing_options(string kind)
    {
        string[] args = kind switch
        {
            "missing" => ["check", "--timings"],
            "option" => ["check", "--timings", "--profile", "release"],
            _ => ["check", "--timings", "one.json", "--timings", "two.json"]
        };
        var result = await RunAsync(args);
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("--timings", result.StandardError);
        Assert.Empty(result.StandardOutput);
    }

    [Fact]
    public async Task Cli_reports_a_timing_file_write_failure()
    {
        using var directory = new TestDirectory();
        var result = await RunAsync("--help", "--timings", directory.Path);
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("SHP9001", result.StandardError);
    }

    [WindowsTheory]
    [InlineData("dev")]
    [InlineData("release")]
    public async Task Cli_run_trace_keeps_native_exit_code_and_separates_execution(string profile)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "run.sp");
        var path = Path.Combine(directory.Path, "trace.json");
        await File.WriteAllTextAsync(source, "static class Program { static int Main()=>23; }");
        var result = await RunAsync("run", source, "--profile", profile, "-o", Path.Combine(directory.Path, "run.exe"), "--timings", path);
        Assert.Equal(23, result.ExitCode);
        Assert.Empty(result.StandardError);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(23, json.RootElement.GetProperty("ExitCode").GetInt32());
        var entries = json.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!;
        Assert.Contains(entries, e => e.Phase == "native.link");
        Assert.Contains(entries, e => e.Phase == "program.execute");
        AssertTree(entries);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Native_tracing_preserves_actual_ir_and_machine_code(bool optimize, bool library)
    {
        using var directory = new TestDirectory();
        var timings = new BuildTimings();
        SourceFile[] sources = [new("native.sp", "static class Program { public static int Read(int value)=>value+1; static int Main()=>Read(22); }")];
        var plain = library ? Compilation.CreateLibrary(sources) : Compilation.Create(sources);
        var traced = library ? Compilation.CreateLibraryWithTimings(timings, sources) : Compilation.CreateWithTimings(timings, sources);
        Assert.True(traced.Success);
        var one = Path.Combine(directory.Path, "plain", library ? "program.dll" : "program.exe");
        var two = Path.Combine(directory.Path, "traced", library ? "program.dll" : "program.exe");
        if (library)
        {
            NativeExport[] exports = [new("read", "Program.Read")];
            await NativeBuild.BuildLibraryAsync(plain, one, exports, optimize);
            await NativeBuild.BuildLibraryAsync(traced, two, exports, optimize);
            var module = NativeLibrary.Load(two);
            try { Assert.Equal(23, Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(module, "read"))(22)); }
            finally { NativeLibrary.Free(module); }
        }
        else
        {
            await NativeBuild.BuildAsync(plain, one, optimize);
            await NativeBuild.BuildAsync(traced, two, optimize);
            Assert.Equal(23, (await ProcessRunner.RunAsync(two, [])).ExitCode);
        }
        foreach (var extension in new[] { ".ll", ".codegen.ll" })
            Assert.Equal(await File.ReadAllTextAsync(Path.ChangeExtension(one, extension)), await File.ReadAllTextAsync(Path.ChangeExtension(two, extension)));
        using var first = new PEReader(File.OpenRead(one));
        using var second = new PEReader(File.OpenRead(two));
        byte[] Text(PEReader pe) => pe.GetSectionData(pe.PEHeaders.SectionHeaders.Single(s => s.Name == ".text").VirtualAddress).GetContent().ToArray();
        Assert.Equal(Text(first), Text(second));
        Assert.Equal(optimize, timings.Entries.Any(e => e.Phase == "llvm.optimize"));
        foreach (var phase in new[] { "llvm.initialize", "llvm.parse-verify", "llvm.target-layout", "llvm.function-sections", "llvm.data-sections", "llvm.snapshot", "llvm.object", "native.toolchain", "native.startup", "native.link" })
            Assert.Contains(timings.Entries, e => e.Phase == phase);
        AssertTree(timings.Entries);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Native_ir_failure_closes_metrics_without_claiming_codegen(bool optimize)
    {
        using var directory = new TestDirectory();
        var timings = new BuildTimings();
        Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject("invalid llvm", Path.Combine(directory.Path, "bad.obj"), optimize, timings: timings));
        Assert.Contains(timings.Entries, e => e.Phase == "llvm.parse-verify");
        Assert.DoesNotContain(timings.Entries, e => e.Phase == "llvm.object");
        using (timings.Measure("after-error")) { }
        Assert.Null(timings.Entries[^1].ParentIndex);
        AssertTree(timings.Entries);
    }

    private static void AssertTree(IReadOnlyList<BuildTimingEntry> entries)
    {
        Assert.NotEmpty(entries);
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            Assert.True(entry.StartTicks >= 0 && entry.EndTicks >= entry.StartTicks);
            Assert.True(entry.ManagedAllocatedBytes >= 0);
            if (entry.ParentIndex is not { } index) continue;
            Assert.InRange(index, 0, i - 1);
            var parent = entries[index];
            Assert.True(parent.StartTicks <= entry.StartTicks && parent.EndTicks >= entry.EndTicks);
        }
    }

    private static Task<ProcessResult> RunAsync(params string[] args) =>
        ProcessRunner.RunAsync("dotnet", [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args]);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(int value);
}
