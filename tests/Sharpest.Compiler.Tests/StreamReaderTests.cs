using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StreamReaderTests
{
    private static Compilation Compile(string body, string imports = "using System;using System.IO;", string members = "") =>
        Compilation.Create(new SourceFile("reader.sp", imports + "static class Program{" + members + "static int Main(string[] args){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "StreamReader")]
    [InlineData("using System;using R=System.IO.StreamReader;", "R")]
    [InlineData("global using IO=System.IO;using System;", "IO.StreamReader")]
    public void Reader_imports_install_stream_ownership_and_the_validator(string imports, string type)
    {
        var compilation = Compile("if(false){using " + type + " reader=new(\"unused\");string? line=reader.ReadLine();}return 7;", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotNull(Assert.Single(compilation.Hir!.Types, value => value.FullName == "System.IO.StreamReader").Disposer);
        Assert.NotNull(Assert.Single(compilation.Hir.Types, value => value.FullName == "System.IO.FileStream").Disposer);
        Assert.Contains(compilation.Hir.Functions, value => value.Symbol.FullName == "Sharpest.CompilerRuntime.Text.Utf8.TryCountRunes");
    }

    [Theory]
    [InlineData("using StreamReader reader=new(\"unused\");reader.Dispose();reader.ReadLine();", "OWN2001")]
    [InlineData("StreamReader reader=new(\"unused\");ref readonly StreamReader alias=ref reader;reader.Dispose();Alive(alias);", "OWN2002")]
    [InlineData("using StreamReader reader=new(\"unused\");reader=new(\"other\");", "SHP3070")]
    public void Readers_keep_existing_resource_and_borrow_rules(string body, string code)
    {
        Assert.Contains(Compile(body + "return 0;", members: "static int Alive(in StreamReader reader)=>7;").Diagnostics, value => value.Code == code);
    }

    [Theory]
    [InlineData("namespace System{interface IDisposable{void Dispose();}}")]
    [InlineData("namespace System.IDisposable{class Value{}}")]
    [InlineData("namespace System.IO{class FileStream{}}")]
    [InlineData("namespace System.IO.FileStream{class Value{}}")]
    public void A_source_dependency_cannot_silently_remove_native_resource_cleanup(string declarations)
    {
        Assert.Contains(Compile("StreamReader? reader=null;return 0;", imports: "using System.IO;" + declarations).Diagnostics,
            value => value.Code == "SHP3070");
    }

    [Fact]
    public void Source_shadowing_and_other_utf8_users_do_not_duplicate_or_forge_the_reader_runtime()
    {
        var shadow = Compilation.Create(new SourceFile("<sharpest-runtime>/StreamReader.sp",
            "namespace System.IO{class StreamReader{public static int Check(bool value)=>7;}}" +
            "static class Program{static int Main()=>System.IO.StreamReader.Check(true);}"));
        Assert.True(shadow.Success, string.Join("\n", shadow.Diagnostics));
        Assert.Equal(7, shadow.Interpret());
        Assert.DoesNotContain("@__imp_CreateFileW", shadow.EmitLlvm());
        var mixed = Compile("var value=string.FromUtf8(new byte[]{65});if(false){File.ReadAllText(\"unused\");" +
            "using StreamReader reader=new(\"unused\");}return value.Unwrap().ByteLength;");
        Assert.True(mixed.Success, string.Join("\n", mixed.Diagnostics));
        Assert.Equal(1, mixed.Interpret());
    }

    [Theory]
    [InlineData("new StreamReader();")]
    [InlineData("using StreamReader reader=new(\"unused\",7);")]
    [InlineData("using StreamReader reader=new(\"unused\");reader.ReadToEnd();")]
    public void Unopened_constructor_and_text_reader_shapes_are_rejected(string body) =>
        Assert.False(Compile(body + "return 0;").Success);

    [WindowsTheory]
    [InlineData("", false)] [InlineData("", true)] [InlineData("a", false)] [InlineData("é", false)]
    [InlineData("\r\n\r\n", false)] [InlineData("A中😀\0\rB\nC\r\n尾行", true)]
    [InlineData("\uFEFFcontent", true)]
    public void Interpreter_handles_bom_lines_eof_and_same_process_field_cleanup(string text, bool bom)
    {
        using var directory = new TestDirectory();
        var input = Path.Combine(directory.Path, "来源中😀.txt");
        var output = Path.Combine(directory.Path, "output.txt");
        File.WriteAllBytes(input, (bom ? new byte[] { 239, 187, 191 } : []).Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        var compilation = Compile("int code=Copy(args[0],args[1]);if(code!=0)return code;using FileStream reopen=new(args[0],FileMode.Open,FileAccess.Read,FileShare.None);return 0;",
            members: "static int Copy(in string source,in string target){using StreamReader reader=new(source);" +
            "using FileStream output=new(target,FileMode.Create,FileAccess.Write);while(true){string? maybe=reader.ReadLine();" +
            "if(maybe==null){if(reader.ReadLine()!=null)return 1;if(!reader.TryReadLine(out maybe)||maybe!=null)return 2;break;}" +
            "string line=(string)maybe;output.Write(line.AsBytes());output.Write([10]);}return 0;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([input, output]);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Single(result.Events, value => value.StartsWith("dispose:System.IO.StreamReader#"));
        Assert.Equal(3, result.Events.Count(value => value.StartsWith("dispose:System.IO.FileStream#")));
        using var reference = new StringReader(text);
        var expected = new StringBuilder();
        while (reference.ReadLine() is { } line) expected.Append(line).Append('\n');
        Assert.Equal(Encoding.UTF8.GetBytes(expected.ToString()), File.ReadAllBytes(output));
    }

    [WindowsTheory]
    [InlineData(new byte[] { 255 })] [InlineData(new byte[] { 239 })]
    [InlineData(new byte[] { 237, 160, 128 })] [InlineData(new byte[] { 65, 10, 255, 10 })]
    public void Try_read_line_returns_null_on_sticky_errors_and_successful_eof(byte[] bytes)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "invalid.txt");
        File.WriteAllBytes(path, bytes);
        var compilation = Compile("using StreamReader reader=new(args[0]);string? line=\"old\";" +
            "while(reader.TryReadLine(out line)){if(line==null)return 1;}" +
            "return line==null&&!reader.TryReadLine(out line)&&line==null?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([path]);
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [WindowsTheory] [InlineData("")]
    public void Try_open_reports_expected_errors_without_retaining_a_file(string emptyPath)
    {
        using var directory = new TestDirectory();
        var compilation = Compile("return StreamReader.TryOpen(args[0],out StreamReader? reader)?0:7;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var path in new[] { emptyPath, "bad\0path", Path.Combine(directory.Path, "missing.txt"), directory.Path, "NUL" })
        {
            var result = compilation.InterpretWithResources([path]);
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
        }
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_one_native_reader_with_boundary_long_lines_and_try_failures(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "StreamReader");
        var compilation = Compilation.Create(new SourceFile("reader.sp", await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"))));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "reader.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(25));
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
