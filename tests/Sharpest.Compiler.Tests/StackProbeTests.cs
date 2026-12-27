using System.Diagnostics;
using System.Globalization;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Sharpest.StackProbes;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StackProbeTests
{
    [WindowsTheory]
    [InlineData(254, false)]
    [InlineData(254, true)]
    [InlineData(255, false)]
    [InlineData(255, true)]
    public async Task Original_deep_expressions_link_and_execute(int depth, bool optimize)
    {
        var compilation = FrontendTests.Compile(DeepSource(depth));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "nested.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
        AssertNativeOnly(build.ExecutablePath);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Original_deep_expression_exports_link_and_execute(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("nested.sp", DeepSource(255)));
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        var one = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(first.Path, "nested.dll"),
            [new("run", "Program.Main")], optimize);
        var two = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(second.Path, "nested.dll"),
            [new("run", "Program.Main")], optimize);
        Assert.Equal(await File.ReadAllBytesAsync(one.ObjectPath), await File.ReadAllBytesAsync(two.ObjectPath));
        Assert.Equal(await File.ReadAllBytesAsync(one.LibraryPath), await File.ReadAllBytesAsync(two.LibraryPath));
        AssertNativeOnly(one.LibraryPath);
        var handle = NativeLibrary.Load(one.LibraryPath);
        try { Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))()); }
        finally { NativeLibrary.Free(handle); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Backend_probes_real_pages_and_preserves_register_and_stack_arguments(bool optimize)
    {
        using var directory = new TestDirectory();
        var dll = Path.Combine(directory.Path, "probe.dll");
        await Probe.BuildBackendAsync(dll, optimize);
        Assert.Equal(Probe.Arguments.Select(Probe.Expected), Probe.Call(dll));
        AssertNativeOnly(dll);
        var exe = Path.Combine(directory.Path, "observer.exe");
        await Probe.BuildBackendAsync(exe, optimize);
        var result = await ProcessRunner.RunAsync(exe, []);
        Assert.True(result.ExitCode == 0, $"Exit {result.ExitCode}: {result.StandardOutput}\n{result.StandardError}");
        Assert.Empty(result.StandardError);
        var values = result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => ulong.Parse(line, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(8, values.Length);
        Assert.True(values[0] < values[2] && values[2] < values[1]);
        Assert.Equal(131072UL, values[1]-values[2]);
        Assert.Equal(8192UL, values[3]); // MEM_RESERVE
        Assert.Equal(0UL, values[4]);
        Assert.Equal(4096UL, values[5]); // MEM_COMMIT
        Assert.Equal(4UL, values[6]); // PAGE_READWRITE, without PAGE_GUARD
        Assert.Equal(123457072UL, values[7]);
        AssertNativeOnly(exe);
        using var pe = new PEReader(File.OpenRead(exe));
        Assert.True(pe.PEHeaders.PEHeader!.SizeOfStackCommit < 262144);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Large_frame_executables_are_reproducible(bool optimize)
    {
        var compilation = FrontendTests.Compile(DeepSource(254));
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        var one = await NativeBuild.BuildAsync(compilation, Path.Combine(first.Path, "same.exe"), optimize);
        var two = await NativeBuild.BuildAsync(compilation, Path.Combine(second.Path, "same.exe"), optimize);
        Assert.Equal(await File.ReadAllBytesAsync(one.ObjectPath), await File.ReadAllBytesAsync(two.ObjectPath));
        Assert.Equal(await File.ReadAllBytesAsync(one.ExecutablePath), await File.ReadAllBytesAsync(two.ExecutablePath));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_explicit_runtime_library_fails_before_creating_outputs(bool library)
    {
        using var directory = new TestDirectory();
        var discovered = NativeToolchain.Discover();
        var toolchain = discovered with { RuntimeLibraryPath = Path.Combine(directory.Path, "absent.lib") };
        var compilation = FrontendTests.Compile("static class Program { public static int Main() => 7; }");
        var output = Path.Combine(directory.Path, "absent", library ? "small.dll" : "small.exe");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => library
            ? NativeBuild.BuildLibraryAsync(compilation, output, [new("run", "Program.Main")], toolchain: toolchain)
            : (Task)NativeBuild.BuildAsync(compilation, output, toolchain: toolchain));
        Assert.Contains("SHARPEST_NATIVE_RUNTIME_LIB", error.Message);
        Assert.False(Directory.Exists(Path.GetDirectoryName(output)));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_argument_toolchain_still_resolves_runtime(bool library)
    {
        var discovered = NativeToolchain.Discover();
        Assert.True(File.Exists(discovered.RuntimeLibraryPath));
        var toolchain = new NativeToolchain(discovered.LinkerPath, discovered.Kernel32Path);
        var compilation = FrontendTests.Compile(DeepSource(254));
        using var directory = new TestDirectory();
        if (library)
            await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "nested.dll"),
                [new("run", "Program.Main")], toolchain: toolchain);
        else await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "nested.exe"), toolchain: toolchain);
    }

    [WindowsTheory]
    [InlineData(254, false)]
    [InlineData(255, true)]
    public async Task Cold_cli_compiles_deep_expressions(int depth, bool optimize)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "cold.sp");
        var executable = Path.Combine(directory.Path, "cold.exe");
        await File.WriteAllTextAsync(source, DeepSource(depth));
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in new[]{Path.Combine(AppContext.BaseDirectory, "sharpest.dll"),
            "build", source, "--profile", optimize ? "release" : "dev", "-o", executable}) start.ArgumentList.Add(argument);
        start.Environment["DOTNET_TieredCompilation"] = "1";
        start.Environment["DOTNET_TC_QuickJit"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, $"Exit {process.ExitCode}: {await stdout}\n{await stderr}");
        Assert.Equal(7, (await ProcessRunner.RunAsync(executable, [])).ExitCode);
        AssertNativeOnly(executable);
    }

    private static string DeepSource(int depth) => Probe.DeepSource(depth);

    private static void AssertNativeOnly(string path)
    {
        using var pe = new PEReader(File.OpenRead(path));
        Assert.False(pe.HasMetadata);
        Assert.Null(pe.PEHeaders.CorHeader);
        Assert.Equal(Machine.Amd64, pe.PEHeaders.CoffHeader.Machine);
        var importRva = pe.PEHeaders.PEHeader!.ImportTableDirectory.RelativeVirtualAddress;
        if (importRva == 0) return;
        var imports = pe.GetSectionData(importRva).GetReader();
        while (imports.RemainingBytes >= 20)
        {
            var originalThunk = imports.ReadInt32();
            imports.ReadInt32();
            imports.ReadInt32();
            var name = imports.ReadInt32();
            var thunk = imports.ReadInt32();
            if (originalThunk == 0 && name == 0 && thunk == 0) break;
            var reader = pe.GetSectionData(name).GetReader();
            var bytes = new List<byte>();
            byte next;
            while ((next = reader.ReadByte()) != 0) bytes.Add(next);
            Assert.Equal("KERNEL32.dll", Encoding.ASCII.GetString(bytes.ToArray()), ignoreCase: true);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
