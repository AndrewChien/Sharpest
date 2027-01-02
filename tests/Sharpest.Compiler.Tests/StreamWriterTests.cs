using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StreamWriterTests
{
    private static Compilation Compile(string body, string imports = "using System;using System.IO;", string members = "") =>
        Compilation.Create(new SourceFile("writer.sp", imports + "static class Program{" + members + "static int Main(string[] args){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "StreamWriter")]
    [InlineData("using System;using W=System.IO.StreamWriter;", "W")]
    [InlineData("global using IO=System.IO;using System;", "IO.StreamWriter")]
    public void Writers_bind_imports_named_arguments_and_disposal_without_loading_a_decoder(string imports, string type)
    {
        var compilation = Compile("if(false){using " + type + " writer=new(\"unused\",append:false);" +
            "writer.Write(value:\"text\");writer.WriteLine(value:\"中😀\");writer.WriteLine();writer.Flush();}return 7;", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotNull(Assert.Single(compilation.Hir!.Types, value => value.FullName == "System.IO.StreamWriter").Disposer);
        Assert.DoesNotContain(compilation.Hir.Functions, value => value.Symbol.FullName == "Sharpest.CompilerRuntime.Text.Utf8.TryCountRunes");
    }

    [Theory]
    [InlineData("StreamWriter writer=new(\"unused\");writer.Dispose();writer.Write(\"x\");", "OWN2001")]
    [InlineData("StreamWriter writer=new(\"unused\");ref readonly StreamWriter alias=ref writer;writer.Dispose();Alive(alias);", "OWN2002")]
    [InlineData("using StreamWriter writer=new(\"unused\");writer=new(\"other\");", "SHP3070")]
    public void Writers_keep_resource_consumption_and_borrow_rules(string body, string code)
    {
        Assert.Contains(Compile(body + "return 0;", members: "static int Alive(in StreamWriter writer)=>7;").Diagnostics,
            value => value.Code == code);
    }

    [Theory]
    [InlineData("namespace System{interface IDisposable{void Dispose();}}")]
    [InlineData("namespace System.IDisposable{class Value{}}")]
    [InlineData("namespace System.IO{class FileStream{}}")]
    [InlineData("namespace System.IO.FileStream{class Value{}}")]
    public void Source_dependencies_cannot_silently_remove_flush_and_close(string declarations) =>
        Assert.Contains(Compile("StreamWriter? writer=null;return 0;", imports: "using System.IO;" + declarations).Diagnostics,
            value => value.Code == "SHP3070");

    [Fact]
    public void Source_shadowing_stays_ordinary_and_reader_file_and_writer_dependencies_can_coexist()
    {
        var shadow = Compilation.Create(new SourceFile("<sharpest-runtime>/StreamWriter.sp",
            "namespace System.IO{class StreamWriter{public static int Check(bool value)=>7;}}" +
            "static class Program{static int Main()=>System.IO.StreamWriter.Check(true);}"));
        Assert.True(shadow.Success, string.Join("\n", shadow.Diagnostics));
        Assert.Equal(7, shadow.Interpret());
        Assert.DoesNotContain("@__imp_CreateFileW", shadow.EmitLlvm());
        var mixed = Compile("if(false){File.ReadAllText(\"unused\");using StreamReader reader=new(\"unused\");" +
            "using StreamWriter writer=new(\"unused\");}return 7;");
        Assert.True(mixed.Success, string.Join("\n", mixed.Diagnostics));
        Assert.Equal(7, mixed.Interpret());
        Assert.False(Compile("return 0;", members: "static void Bad(in StreamWriter writer){writer.Flush();}").Success);
    }

    [Theory]
    [InlineData("new StreamWriter();")]
    [InlineData("using StreamWriter writer=new(\"unused\",7);")]
    [InlineData("using StreamWriter writer=new(\"unused\");writer.Write(7);")]
    [InlineData("using StreamWriter writer=new(\"unused\");writer.AutoFlush=true;")]
    public void Unopened_text_writer_shapes_are_rejected(string body) => Assert.False(Compile(body + "return 0;").Success);

    [WindowsTheory]
    [InlineData(1)] [InlineData(513)]
    public void Buffered_writes_do_not_allocate_per_call_and_disposal_flushes_before_closing(int repetitions)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "写入中😀.txt");
        var literal = System.Text.Json.JsonSerializer.Serialize(path);
        var compilation = Compile("using StreamWriter writer=new(" + literal + ");for(int i=0;i<" + repetitions +
            ";i++){writer.Write(\"中\");writer.WriteLine(\"😀\");}return 7;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Single(result.Events, value => value.StartsWith("dispose:System.IO.StreamWriter#"));
        Assert.Single(result.Events, value => value.StartsWith("dispose:System.IO.FileStream#"));
        Assert.Equal(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("中😀\r\n", repetitions))), File.ReadAllBytes(path));
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public void Create_and_append_preserve_exact_utf8_contents_and_empty_flushes(bool append)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "append.txt");
        var prefix = new byte[] { 255, 0, 9 };
        File.WriteAllBytes(path, prefix);
        var compilation = Compile("using StreamWriter writer=new(args[0]," + (append ? "true" : "false") +
            ");if(!writer.TryFlush())return 1;if(!writer.TryWrite(\"A中😀\\0\\uFEFF\"))return 2;" +
            "if(!writer.TryWriteLine())return 3;return writer.TryFlush()&&writer.TryFlush()?7:4;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([path]);
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        var expected = (append ? prefix : []).Concat(Encoding.UTF8.GetBytes("A中😀\0\uFEFF\r\n")).ToArray();
        Assert.Equal(expected, File.ReadAllBytes(path));
    }

    [WindowsTheory] [InlineData(7)]
    public void Flush_exposes_pending_bytes_and_generic_consumption_closes_in_the_same_process(int expected)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "flush.txt");
        var compilation = Compile("int code=Write(args[0]);if(code!=0)return code;" +
            "using FileStream reopened=new(args[0],FileMode.Open,FileAccess.Read,FileShare.None);return reopened.Length==6?7:0;",
            members: "static void Release<T>(T resource)where T:IDisposable{resource.Dispose();}" +
            "static int Write(in string path){StreamWriter first=new(path);StreamWriter writer=first;writer.Write(\"A\");" +
            "using(FileStream observer=new(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){" +
            "if(observer.Length!=0)return 1;writer.Flush();if(observer.Length!=1)return 2;}" +
            "writer.WriteLine(\"中\");Release(writer);return 0;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([path]);
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(Encoding.UTF8.GetBytes("A中\r\n"), File.ReadAllBytes(path));
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public void Try_open_reports_path_and_sharing_errors_with_null_output(bool append)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "locked.txt");
        File.WriteAllBytes(path, [7]);
        using var locked = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var compilation = Compile("bool success=StreamWriter.TryOpen(args[0]," + (append ? "true" : "false") +
            ",out StreamWriter? writer);return !success&&writer==null?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var invalid in new[] { "", "bad\0path", Path.Combine(directory.Path, "missing", "out.txt"), directory.Path, "NUL", path })
        {
            var result = compilation.InterpretWithResources([invalid]);
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
        }
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_one_native_writer_with_buffer_edges_append_and_cleanup(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "StreamWriter");
        var compilation = Compilation.Create(new SourceFile("writer.sp", await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"))));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "writer.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(25));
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
