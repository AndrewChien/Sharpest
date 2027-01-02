using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StreamReaderToEndTests
{
    private static Compilation Compile(string body, string imports = "using System;using System.IO;", string members = "") =>
        Compilation.Create(new SourceFile("reader-to-end.sp", imports + "static class Program{" + members + "static int Main(string[] args){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "StreamReader")]
    [InlineData("using System;using R=System.IO.StreamReader;", "R")]
    [InlineData("global using IO=System.IO;using System;", "IO.StreamReader")]
    public void Remaining_text_binds_existing_imports_and_named_outputs(string imports, string type)
    {
        var compilation = Compile("if(false){using " + type + " reader=new(\"unused\");string text=reader.ReadToEnd();" +
            "reader.TryReadToEnd(contents:out text);}return 7;", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("StreamReader reader=new(\"unused\");reader.Dispose();reader.ReadToEnd();", "OWN2001")]
    [InlineData("StreamReader reader=new(\"unused\");ref readonly StreamReader alias=ref reader;reader.ReadToEnd();Alive(alias);", "OWN2002")]
    public void Remaining_reads_keep_existing_consumption_and_exclusive_access(string body, string code) =>
        Assert.Contains(Compile(body + "return 0;", members: "static int Alive(in StreamReader reader)=>7;").Diagnostics, value => value.Code == code);

    [Fact]
    public void Readonly_reader_cannot_advance_the_file() =>
        Assert.False(Compile("return 0;", members: "static string Bad(in StreamReader reader)=>reader.ReadToEnd();").Success);

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public void Remaining_reads_preserve_bytes_after_lines_and_repeated_eof(bool skipLine)
    {
        using var directory = new TestDirectory();
        var input = Path.Combine(directory.Path, "来源中😀.txt");
        var output = Path.Combine(directory.Path, "out.txt");
        var compilation = Compile("int result=Copy(args[0],args[1],args[2]);if(result!=0)return result;" +
            "using FileStream reopen=new(args[0],FileMode.Open,FileAccess.Read,FileShare.None);return 0;", members:
            "static int Copy(in string source,in string target,in string expectedFirst){using StreamReader reader=new(source);" +
            "string? first=null;if(" + (skipLine ? "true" : "false") + ")first=reader.ReadLine();" +
            "string text=string.FromUtf8(new byte[]{111,108,100}).Unwrap();if(!reader.TryReadToEnd(out text))return 1;" +
            "if(reader.ReadToEnd().ByteLength!=0)return 2;if(!reader.TryReadToEnd(out string empty)||empty.ByteLength!=0)return 3;" +
            "if(!reader.TryReadLine(out string? line)||line!=null)return 4;" +
            "if(first!=null&&(string)first!=expectedFirst)return 5;File.WriteAllText(target,text);return 0;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var raw in new[] { "", "a", "é", "\uFEFF", "\uFEFF\uFEFF中\0\r\n尾\r\n",
            "A中😀\0\rB\nC\r\n尾行", "\r\n\r\n", new string('x', 4095) + "\r\n中😀\r尾",
            new string('x', 4095) + "\r中😀", new string('x', 4094) + "中😀\n尾",
            string.Concat(Enumerable.Repeat("长😀", 1200)) + "\r\n剩余\r\n尾" })
        {
            File.WriteAllBytes(input, Encoding.UTF8.GetBytes(raw));
            var text = raw.StartsWith('\uFEFF') ? raw[1..] : raw;
            using var reference = new StringReader(text);
            var first = skipLine ? reference.ReadLine() : null;
            var expected = reference.ReadToEnd();
            var result = compilation.InterpretWithResources([input, output, first ?? ""]);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
            Assert.Equal(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(output));
            Assert.Single(result.Events, value => value.StartsWith("dispose:System.IO.StreamReader#"));
        }
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public void Bad_remaining_text_clears_owned_output_and_poisons_both_read_methods(bool lineFirst)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "invalid.txt");
        var compilation = Compile("using StreamReader reader=new(args[0]);" +
            (lineFirst ? "string? first=reader.ReadLine();if(first==null||(string)first!=\"prefix\")return 1;" : "") +
            "string text=string.FromUtf8(new byte[]{111}).Unwrap();if(reader.TryReadToEnd(out text)||text.ByteLength!=0)return 2;" +
            "text=\"old\";if(reader.TryReadToEnd(out text)||text.ByteLength!=0)return 3;" +
            "string? line=\"old\";return !reader.TryReadLine(out line)&&line==null?7:4;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var invalid in new byte[][] { [255], [239], [239, 187], [237, 160, 128], [244, 144, 128, 128],
            Encoding.UTF8.GetBytes(new string('x', 4095)).Concat(new byte[] { 240, 159, 152 }).ToArray() })
        {
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes("prefix\r\n").Concat(invalid).ToArray());
            var result = compilation.InterpretWithResources([path]);
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(result.AllocationCount, result.DropCount);
            using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
    }

    [WindowsTheory] [InlineData(0)]
    public void A_line_error_also_prevents_reading_to_end(int expectedLength)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "bad-line.txt");
        File.WriteAllBytes(path, [255, 10, 65]);
        var compilation = Compile("using StreamReader reader=new(args[0]);if(reader.TryReadLine(out string? line))return 7;" +
            "if(reader.TryReadToEnd(out string text))return 8;return text.ByteLength;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources([path]);
        Assert.Equal(expectedLength, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
    }

    [WindowsTheory]
    [InlineData(0, 4)] [InlineData(17, 5)] [InlineData(4096, 5)]
    public void Result_storage_is_transferred_and_empty_repeated_reads_do_not_allocate(int length, int allocations)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "cost.txt");
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(new string('x', length)));
        var literal = System.Text.Json.JsonSerializer.Serialize(path);
        var compilation = Compile("using StreamReader reader=new(" + literal + ");string saved=reader.ReadToEnd();" +
            "for(int i=0;i<5;i++){if(reader.ReadToEnd().ByteLength!=0)return 1;}return saved.ByteLength;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(length, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(result.AllocationCount, result.DropCount);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_one_native_reader_for_remaining_bytes_errors_and_cleanup(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "StreamReaderToEnd");
        var compilation = Compilation.Create(new SourceFile("reader-to-end.sp", await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"))));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "reader.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(25));
        var rust = Path.Combine(directory.Path, "consumer.rs");
        await File.WriteAllTextAsync(rust, await File.ReadAllTextAsync(Path.Combine(inputs, "consumer.rs")));
        var checker = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc", ["--edition=2021", "-C", "opt-level=1", rust, "-o", checker], TimeSpan.FromSeconds(20));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var run = await ProcessRunner.RunAsync(checker, [native.ExecutablePath, directory.Path], TimeSpan.FromSeconds(8));
        Assert.True(run.ExitCode == 0, run.StandardOutput + run.StandardError);
        Assert.Equal("ok", run.StandardOutput.Trim());
    }
}
