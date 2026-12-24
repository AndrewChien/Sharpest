using System.Reflection.PortableExecutable;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) Skip = "原生后端需要 Windows x64。";
    }
}

public sealed class NativeTests
{
    private static readonly Lazy<NativeToolchain> Toolchain = new(NativeToolchain.Discover);

    [WindowsTheory]
    [MemberData(nameof(ProgramCases.Native), MemberType = typeof(ProgramCases))]
    public async Task Native_dev_and_release_match_reference(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(expected, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize, Toolchain.Value);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10));
        Assert.Equal(expected, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Empty(result.StandardError);
        AssertNativeOnly(build.ExecutablePath);
    }

    [WindowsTheory]
    [InlineData("/", 0, false)]
    [InlineData("/", 0, true)]
    [InlineData("%", 0, false)]
    [InlineData("%", 0, true)]
    [InlineData("/", -1, false)]
    [InlineData("/", -1, true)]
    [InlineData("%", -1, false)]
    [InlineData("%", -1, true)]
    public async Task Arithmetic_panic_does_not_become_llvm_undefined_behavior(string op, int divisor, bool optimize)
    {
        var compilation = FrontendTests.Compile($"static class Program {{ static int Main() {{ int x=-2147483648; int y={divisor}; return x {op} y; }} }}");
        Assert.True(compilation.Success);
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize, Toolchain.Value);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, []);
        Assert.Equal(70, result.ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Layout_mismatch_is_rejected_before_machine_code_emission(bool optimize)
    {
        var compilation = FrontendTests.Compile("""
            struct Value { public bool Flag; public int Number; }
            static class Program { static int Main() { Value v=new() { Number=3 }; return v.Number; } }
            """);
        var ir = compilation.EmitLlvm().Replace("%t0 = type { i1, i32 }", "%t0 = type <{ i1, i32 }>");
        Assert.NotEqual(compilation.EmitLlvm(), ir);
        using var directory = new TestDirectory();
        var error = Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(ir,
            Path.Combine(directory.Path, "mismatch.obj"), optimize, compilation.Lir!.Types));
        Assert.Contains("不一致", error.Message);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Repeated_builds_are_identical_across_output_directories(bool optimize)
    {
        var compilation = FrontendTests.Compile("static class Program { static int Main() { int x=4; while(x<20) x+=3; return x; } }");
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        var one = await NativeBuild.BuildAsync(compilation, Path.Combine(first.Path, "same.exe"), optimize, Toolchain.Value);
        var two = await NativeBuild.BuildAsync(compilation, Path.Combine(second.Path, "same.exe"), optimize, Toolchain.Value);
        Assert.Equal(await File.ReadAllBytesAsync(one.ObjectPath), await File.ReadAllBytesAsync(two.ObjectPath));
        Assert.Equal(await File.ReadAllBytesAsync(one.ExecutablePath), await File.ReadAllBytesAsync(two.ExecutablePath));
        var codegenIr = await File.ReadAllTextAsync(Path.ChangeExtension(one.ExecutablePath, ".codegen.ll"));
        // The sidecar must be the post-pipeline module and remain valid input to code generation.
        Assert.Contains("target datalayout", codegenIr);
        if (optimize) Assert.DoesNotContain("alloca", codegenIr);
        else Assert.Contains("alloca", codegenIr);
        var replayObject = Path.Combine(first.Path, "replay.obj");
        NativeLlvm.EmitObject(codegenIr, replayObject, false);
        Assert.True(new FileInfo(replayObject).Length > 0);
    }

    private static void AssertNativeOnly(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        Assert.False(pe.HasMetadata);
        Assert.Null(pe.PEHeaders.CorHeader);
        Assert.Equal(Machine.Amd64, pe.PEHeaders.CoffHeader.Machine);
        var imports = pe.GetSectionData(pe.PEHeaders.PEHeader!.ImportTableDirectory.RelativeVirtualAddress).GetReader();
        var names = new List<string>();
        while (imports.RemainingBytes >= 20)
        {
            var originalFirstThunk = imports.ReadInt32();
            imports.ReadInt32();
            imports.ReadInt32();
            var nameRva = imports.ReadInt32();
            var firstThunk = imports.ReadInt32();
            if (originalFirstThunk == 0 && nameRva == 0 && firstThunk == 0) break;
            var reader = pe.GetSectionData(nameRva).GetReader();
            var bytes = new List<byte>();
            byte next;
            while ((next = reader.ReadByte()) != 0) bytes.Add(next);
            names.Add(Encoding.ASCII.GetString(bytes.ToArray()));
        }
        Assert.Equal(["KERNEL32.dll"], names);
    }
}

internal sealed class TestDirectory : IDisposable
{
    private static readonly string Root = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Sharpest.Tests"));
    public string Path { get; } = System.IO.Path.Combine(Root, Guid.NewGuid().ToString("N"));
    public TestDirectory() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        var resolved = System.IO.Path.GetFullPath(Path);
        if (!resolved.StartsWith(Root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("测试临时目录超出 Sharpest.Tests 范围。");
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Delete(resolved, recursive: true); return; }
            catch (Exception error) when (OperatingSystem.IsWindows() && attempt < 5 &&
                error is IOException or UnauthorizedAccessException)
            {
                // Windows may briefly retain a just-exited image; persistent failures still throw.
                Thread.Sleep(50 << attempt);
            }
        }
    }
}
