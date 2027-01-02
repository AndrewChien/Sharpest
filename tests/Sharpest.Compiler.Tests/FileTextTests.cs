using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FileTextTests
{
    private static Compilation Compile(string body, string imports = "using System;using System.IO;", string members = "") =>
        Compilation.Create(new SourceFile("text-files.sp", imports + "static class Program{" + members + "static int Main(string[] args){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "File")]
    [InlineData("using System;using F=System.IO.File;", "F")]
    [InlineData("global using IO=System.IO;using System;", "IO.File")]
    [InlineData("using System;using static System.IO.File;", "")]
    public void Text_methods_resolve_imports_and_install_the_utf8_validator(string imports, string name)
    {
        var prefix = name.Length == 0 ? "" : name + ".";
        var compilation = Compile("if(false){string text=" + prefix + "ReadAllText(\"unused\");" +
            prefix + "WriteAllText(\"unused\",text);}return 7;", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Contains(compilation.Hir!.Functions, function => function.Symbol.FullName == "Sharpest.CompilerRuntime.Text.Utf8.TryCountRunes");
    }

    [Fact]
    public void Text_arguments_are_borrowed_and_method_groups_keep_named_parameters()
    {
        var compilation = Compile("Reader read=File.ReadAllText;Writer write=File.WriteAllText;" +
            "string path=\"unused\",text=\"中😀\";if(false){string loaded=read(path);write(path,text);" +
            "File.WriteAllText(contents:text,path:path);bool ok=File.TryReadAllText(path,out string result);}" +
            "return path.ByteLength+text.ByteLength;", members:
            "delegate string Reader(in string path);delegate void Writer(in string path,in string contents);");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(13, compilation.Interpret());
    }

    [Fact]
    public void Binary_and_write_only_calls_do_not_load_the_decoder_and_source_types_shadow_the_facade()
    {
        foreach (var body in new[] { "if(false)File.ReadAllBytes(\"unused\");return 7;",
            "if(false)File.WriteAllText(\"unused\",\"text\");return 7;" })
        {
            var compilation = Compile(body);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.FullName == "Sharpest.CompilerRuntime.Text.Utf8.TryCountRunes");
        }
        var shadow = Compile("return System.IO.File.ReadAllText();", "namespace System.IO{static class File{public static int ReadAllText()=>7;}}");
        Assert.True(shadow.Success, string.Join("\n", shadow.Diagnostics));
        Assert.Equal(7, shadow.Interpret());
        Assert.DoesNotContain("@__imp_CreateFileW", shadow.EmitLlvm());
    }

    [Fact]
    public void File_reads_cannot_replace_the_trusted_validator_and_explicit_construction_does_not_load_it_twice()
    {
        var valid = Compile("var decoded=string.FromUtf8(new byte[]{65});if(false)File.ReadAllText(\"unused\");return decoded.Unwrap().ByteLength;");
        Assert.True(valid.Success, string.Join("\n", valid.Diagnostics));
        Assert.Equal(1, valid.Interpret());
        var invalid = Compile("if(false)File.ReadAllText(\"unused\");return 0;",
            "using System;using System.IO;namespace Sharpest.CompilerRuntime.Text{static class Utf8{" +
            "public static bool TryCountRunes(ReadOnlySpan<byte> bytes,out int count,out int error){count=0;error=0;return true;}}}");
        Assert.False(invalid.Success);
    }

    [Theory]
    [InlineData("File.ReadAllText(7);")]
    [InlineData("File.WriteAllText(\"unused\",new byte[0]);")]
    [InlineData("File.ReadAllText(\"unused\",0);")]
    public void Invalid_text_shapes_are_rejected(string body) => Assert.False(Compile(body + "return 0;").Success);

    [WindowsTheory]
    [InlineData("", false)] [InlineData("", true)] [InlineData("A", false)] [InlineData("é", false)]
    [InlineData("abc", false)] [InlineData("A中😀\0\r\n", false)] [InlineData("A中😀\0\r\n", true)]
    [InlineData("\uFEFFcontent", true)]
    public void Interpreter_reads_utf8_strips_one_preamble_and_reuses_the_file_buffer(string text, bool bom)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "文本中😀.txt");
        var bytes = (bom ? new byte[] { 239, 187, 191 } : []).Concat(Encoding.UTF8.GetBytes(text)).ToArray();
        File.WriteAllBytes(path, bytes);
        var compilation = Compile("string text=File.ReadAllText(args[0]);File.WriteAllText(args[1],text);return text.ByteLength;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var output = Path.Combine(directory.Path, "output.txt");
        var result = compilation.InterpretWithResources([path, output]);
        Assert.Equal(Encoding.UTF8.GetByteCount(text), result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(Encoding.UTF8.GetBytes(text), File.ReadAllBytes(output));
        Assert.Equal(bytes, File.ReadAllBytes(path));
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var read = Compile("string text=File.ReadAllText(" + System.Text.Json.JsonSerializer.Serialize(path) + ");return text.ByteLength;");
        Assert.True(read.Success, string.Join("\n", read.Diagnostics));
        exclusive.Dispose();
        var owned = read.InterpretWithResources();
        Assert.Equal(Encoding.UTF8.GetByteCount(text), owned.ExitCode);
        Assert.Equal(text.Length == 0 ? 1 : 2, owned.AllocationCount);
        Assert.Equal(owned.AllocationCount, owned.DropCount);
    }

    [WindowsTheory]
    [InlineData(new byte[] { 255 })] [InlineData(new byte[] { 239 })] [InlineData(new byte[] { 239, 187 })]
    [InlineData(new byte[] { 237, 160, 128 })] [InlineData(new byte[] { 239, 187, 191, 244, 144, 128, 128 })]
    [InlineData(new byte[] { 255, 254, 65, 0 })]
    public void Invalid_encoding_returns_false_with_empty_output_and_closes_the_file(byte[] bytes)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "invalid.txt");
        File.WriteAllBytes(path, bytes);
        var compilation = Compile("string old=string.FromUtf8(new byte[]{65}).Unwrap();" +
            "bool ok=File.TryReadAllText(args[0],out old);return !ok&&old.ByteLength==0?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([path]);
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [WindowsTheory] [InlineData(true)]
    public void Try_text_io_errors_are_normal_failures_and_empty_writes_truncate_without_a_preamble(bool useTry)
    {
        using var directory = new TestDirectory();
        var compilation = Compile("string text=\"keep\";bool read=File.TryReadAllText(args[0],out text);" +
            "bool write=File.TryWriteAllText(args[0],\"内容\");return !read&&!write&&text.ByteLength==0?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var path in new[] { "", "bad\0path", Path.Combine(directory.Path, "missing", "text.txt"), directory.Path, "NUL" })
        {
            var result = compilation.InterpretWithResources([path]);
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
        }
        var output = Path.Combine(directory.Path, "empty.txt");
        File.WriteAllText(output, "previous");
        var empty = Compile(useTry ? "return File.TryWriteAllText(args[0],\"\")?0:1;" : "File.WriteAllText(args[0],\"\");return 0;");
        Assert.True(empty.Success, string.Join("\n", empty.Diagnostics));
        Assert.Equal(0, empty.Interpret([output]));
        Assert.Empty(File.ReadAllBytes(output));
        using var locked = File.Open(output, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(7, compilation.Interpret([output]));
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_one_native_text_program_with_bom_utf8_errors_and_try_failures(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "FileText");
        var compilation = Compilation.Create(new SourceFile("text.sp", await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"))));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "text.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(25));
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
