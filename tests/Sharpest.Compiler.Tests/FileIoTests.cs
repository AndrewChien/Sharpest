using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FileIoTests
{
    private static Compilation Compile(string body, string imports = "using System;using System.IO;", string members = "") =>
        Compilation.Create(new SourceFile("files.sp", imports + "static class Program{" + members + "static int Main(){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "nameof(File.ReadAllBytes)")]
    [InlineData("using System;using F=System.IO.File;", "nameof(F.ReadAllBytes)")]
    [InlineData("using System;using IO=System.IO;", "nameof(IO.File.ReadAllBytes)")]
    [InlineData("global using static System.IO.File;using System;", "nameof(ReadAllBytes)")]
    public void Facade_resolves_existing_imports_and_only_supplies_a_trusted_panic_guard(string imports, string name)
    {
        var compilation = Compile("return " + name + "==\"ReadAllBytes\"?7:0;", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var ir = compilation.EmitLlvm();
        Assert.Contains("@__imp_CreateFileW", ir);
        Assert.Contains("@__imp_CloseHandle", ir);
    }

    [Fact]
    public void File_arguments_are_borrowed_and_signatures_support_method_groups_and_named_order()
    {
        var compilation = Compile("Reader read=File.ReadAllBytes;Writer write=File.WriteAllBytes;string path=\"unused\";" +
            "if(false){byte[] data=read(path);write(bytes:data,path:path);File.WriteAllBytes(bytes:data,path:path);" +
            "ReadOnlySpan<byte> view=data;File.WriteAllBytes(path,view);int length=data.Length+path.ByteLength;}return 7;",
            members:"delegate byte[] Reader(in string path);delegate void Writer(in string path,ReadOnlySpan<byte> bytes);");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("namespace System.IO{static class File{public static int ReadAllBytes(int path)=>7;}}", "System.IO.File.ReadAllBytes(0)")]
    [InlineData("namespace System.IO.File{static class Value{public static int Read()=>7;}}", "System.IO.File.Value.Read()")]
    public void Source_type_and_namespace_shadow_the_facade(string declarations, string expression)
    {
        var compilation = Compile("return " + expression + ";", declarations);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain("@__imp_CreateFileW", compilation.EmitLlvm());
    }

    [Fact]
    public void A_forged_runtime_path_cannot_acquire_the_fatal_check_body()
    {
        var compilation = Compilation.Create(new SourceFile("<sharpest-runtime>/File.sp",
            "namespace System.IO{static class File{public static int Check(bool invalid)=>7;}}" +
            "static class Program{static int Main()=>System.IO.File.Check(true);}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("File.ReadAllBytes(7);")]
    [InlineData("File.WriteAllBytes(\"unused\",new int[0]);")]
    [InlineData("File.WriteAllBytes(\"unused\",null);")]
    [InlineData("File.ReadAllLines(\"unused\");")]
    [InlineData("File.Check(true);")]
    public void Invalid_and_unopened_apis_are_rejected(string body)
    {
        var compilation = Compile(body + "return 0;");
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Try_methods_return_failure_and_read_outputs_are_empty_on_every_failure(bool write)
    {
        using var directory = new TestDirectory();
        var missing = Path.Combine(directory.Path, "missing", "output.bin");
        foreach (var path in new[] { "", "bad\0path", missing, directory.Path, "NUL" })
        {
            var literal = System.Text.Json.JsonSerializer.Serialize(path);
            var compilation = Compile(write
                ? "byte[] data={1,2,3};bool success=File.TryWriteAllBytes(" + literal + ",data);return !success&&data.Length==3&&data[0]==1?7:0;"
                : "byte[] data={1,2,3};bool success=File.TryReadAllBytes(" + literal + ",out data);return !success&&data.Length==0?7:0;");
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
        }
        Assert.False(File.Exists(missing));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Try_methods_preserve_span_windows_and_handle_sharing_failures(bool write)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "window.bin");
        var literal = System.Text.Json.JsonSerializer.Serialize(path);
        var compilation = Compile("Span<byte> data=stackalloc byte[]{91,1,0,255,92};" +
            "if(!File.TryWriteAllBytes(" + literal + ",data.Slice(1,3)))return 1;" +
            "if(!File.TryReadAllBytes(" + literal + ",out byte[] result))return 2;" +
            "return data[0]==91&&data[4]==92&&result.Length==3&&result[0]==1&&result[1]==0&&result[2]==255?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(new byte[] { 1, 0, 255 }, File.ReadAllBytes(path));
        using var locked = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var source = write ? "return File.TryWriteAllBytes(" + literal + ",new byte[0])?0:7;" :
            "return File.TryReadAllBytes(" + literal + ",out byte[] data)?0:7;";
        var failure = Compile(source);
        Assert.True(failure.Success, string.Join("\n", failure.Diagnostics));
        Assert.Equal(7, failure.Interpret());
    }

    [WindowsTheory] [InlineData(0)] [InlineData(257)] [InlineData(1025)]
    public async Task Interpreter_closes_files_preserves_input_and_copies_exact_bytes(int size)
    {
        using var directory = new TestDirectory();
        var source = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestInputs", "FileBytes", "Program.sp"));
        var compilation = Compilation.Create(new SourceFile("copy.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var input = Path.Combine(directory.Path, "来源 中😀 空格.bin");
        var output = Path.Combine(directory.Path, "目标 é.bin");
        var bytes = Enumerable.Range(0, size).Select(index => (byte)(index * 37)).ToArray();
        await File.WriteAllBytesAsync(input, bytes);
        await File.WriteAllBytesAsync(output, new byte[size + 13]);
        var result = compilation.InterpretWithResources([input, output]);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(input));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(output));
        using var inputLock = File.Open(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var outputLock = File.Open(output, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Interpreter_reports_invalid_paths_and_io_errors_without_fake_success(bool write)
    {
        using var directory = new TestDirectory();
        var missing = write ? Path.Combine(directory.Path, "missing", "output.bin") : Path.Combine(directory.Path, "missing.bin");
        foreach (var path in new[] { "", "bad\0path", missing, directory.Path, "NUL" })
        {
            var literal = System.Text.Json.JsonSerializer.Serialize(path);
            var compilation = Compile(write ? "File.WriteAllBytes(" + literal + ",new byte[0]);return 0;" :
                "byte[] bytes=File.ReadAllBytes(" + literal + ");return bytes.Length;");
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        }
        Assert.False(File.Exists(missing));
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_one_native_copy_program_empty_unicode_overwrite_and_errors(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "FileBytes");
        var source = await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"));
        var compilation = Compilation.Create(new SourceFile("copy.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "copy.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(25));
        var rust = Path.Combine(directory.Path, "consumer.rs");
        await File.WriteAllTextAsync(rust, await File.ReadAllTextAsync(Path.Combine(inputs, "consumer.rs")));
        var checker = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc", ["--edition=2021", "-C", "opt-level=1", rust, "-o", checker], TimeSpan.FromSeconds(20));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var run = await ProcessRunner.RunAsync(checker, [native.ExecutablePath, directory.Path], TimeSpan.FromSeconds(5));
        Assert.True(run.ExitCode == 0, run.StandardOutput + run.StandardError);
        Assert.Equal("ok", run.StandardOutput.Trim());
    }
}
