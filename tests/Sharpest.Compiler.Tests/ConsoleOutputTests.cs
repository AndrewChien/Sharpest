using System.Diagnostics;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

[CollectionDefinition(nameof(ConsoleOutputCollection), DisableParallelization = true)]
public sealed class ConsoleOutputCollection;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ConsoleOutputTests
{
    internal const string Source = """
        using System;
        static class Program
        {
            static void Echo(in string text) { Console.Write(text); Console.Write(text); }
            static int Main(string[] args)
            {
                Console.Write("");
                Console.Write("head\0");
                if (args.Length == 0) Console.WriteLine(value: "中😀");
                else Console.WriteLine(value: args[0]);
                Console.WriteLine();
                string text = "first";
                text += "!";
                Echo(text);
                text = "after";
                Console.WriteLine(text);
                return 23;
            }
        }
        """;
    internal const string Expected = "head\0中😀\r\n\r\nfirst!first!after\r\n";

    [Theory]
    [InlineData("Console.Write(\"A中😀\");", "A中😀")]
    [InlineData("Console.WriteLine(\"A中😀\");", "A中😀\r\n")]
    [InlineData("Console.WriteLine();", "\r\n")]
    [InlineData("Console.Write(\"\");", "")]
    [InlineData("Console.WriteLine(\"\");", "\r\n")]
    [InlineData("Console.Write(\"A\\0B\");", "A\0B")]
    public void Literal_output_matches_common_csharp_without_sharpest_heap_allocations(string body, string expected)
    {
        var source = "using System;static class Program{static int Main(){" + body + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var csharpOutput = new StringWriter();
        Assert.Equal(0, CSharpDifferentialTests.ExecuteCSharp(source, output: csharpOutput));
        using var output = new StringWriter();
        var execution = compilation.InterpretWithResources(output: output);
        Assert.Equal(expected, execution.StandardOutput);
        Assert.Equal(expected, output.ToString());
        Assert.Equal(csharpOutput.ToString(), execution.StandardOutput);
        Assert.Equal(0, execution.AllocationCount);
        Assert.Equal(0, execution.DropCount);
    }

    [Fact]
    public void Calls_preserve_order_readonly_input_and_independent_output_capture()
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var csharpOutput = new StringWriter();
        Assert.Equal(23, CSharpDifferentialTests.ExecuteCSharp(Source, programArguments: [], output: csharpOutput));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(23, execution.ExitCode);
        Assert.Equal(Expected, execution.StandardOutput);
        Assert.Equal(csharpOutput.ToString(), execution.StandardOutput);
        Assert.Equal(1, execution.AllocationCount);
        Assert.Equal(1, execution.DropCount);
        var interpreter = new Interpreter(compilation.Hir!);
        Assert.Equal(23, interpreter.Run(["override"]));
        Assert.Equal(Expected.Replace("中😀", "override"), interpreter.StandardOutput);
    }

    [Theory]
    [InlineData("using Out=System.Console;", "Out.WriteLine(\"alias\");")]
    [InlineData("using static System.Console;", "WriteLine(\"alias\");")]
    [InlineData("", "System.Console.WriteLine(\"alias\");")]
    [InlineData("global using System;", "Console.WriteLine(\"alias\");")]
    public void Existing_namespace_alias_and_static_import_resolution_is_preserved(string imports, string body)
    {
        var compilation = FrontendTests.Compile(imports + "static class Program{static int Main(){" + body + "return 0;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal("alias\r\n", compilation.InterpretWithResources().StandardOutput);
    }

    [Fact]
    public void Output_borrows_a_dynamic_string_until_the_call_returns()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){string text=\"A\";text+=\"中😀\";Console.Write(text);Console.WriteLine(text);text=\"after\";return text.ByteLength;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal("A中😀A中😀\r\n", execution.StandardOutput);
        Assert.Equal(5, execution.ExitCode);
        Assert.Equal(1, execution.AllocationCount);
        Assert.Equal(1, execution.DropCount);
    }

    [Fact]
    public void Existing_interpolation_evaluates_once_and_cleans_the_temporary()
    {
        const string source = "using System;static class Program{static int Main(){int index=0;Console.WriteLine($\"{index++}:{index++}\");return index;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var output = new StringWriter();
        Assert.Equal(2, CSharpDifferentialTests.ExecuteCSharp(source, output: output));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(2, execution.ExitCode);
        Assert.Equal("0:1\r\n", execution.StandardOutput);
        Assert.Equal(output.ToString(), execution.StandardOutput);
        Assert.Equal(1, execution.AllocationCount);
        Assert.Equal(1, execution.DropCount);
    }

    [Theory]
    [InlineData("Console.Write();")]
    [InlineData("Console.Write(1.25f);")]
    [InlineData("Console.WriteLine(1.25);")]
    [InlineData("Console.Write(value: \"x\", value: \"y\");")]
    [InlineData("Console.Write(other: \"x\");")]
    [InlineData("Console.WriteLine<int>(1);")]
    public void Unsupported_overloads_and_argument_shapes_are_diagnosed(string body)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){" + body + "}}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Fact]
    public void Moved_input_is_still_rejected()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){string text=\"owned\";string moved=text;Console.Write(text);return moved.ByteLength;}}");
        Assert.Contains(compilation.Diagnostics, d => d.Code == "OWN2001");
    }

    [Fact]
    public void Source_console_type_shadows_the_builtin_without_acquiring_an_intrinsic_body()
    {
        var compilation = Compilation.Create(new SourceFile("<sharpest-runtime>/Console.sp", "namespace System{public static class Console{public static int Write(int value)=>value+1;}}"),
            new SourceFile("main.sp", "using System;static class Program{static int Main()=>Console.Write(41);}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret());
        Assert.DoesNotContain("@WriteFile", compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_program_does_not_reference_output_runtime()
    {
        var compilation = FrontendTests.Compile("static class Program{static int Main()=>42;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.DoesNotContain("@WriteFile", ir);
        Assert.DoesNotContain("@WriteConsoleW", ir);
    }

    private sealed class FailingWriter : StringWriter
    {
        public override void Write(string? value) => throw new IOException("test output failure");
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Reference_skips_the_sink_for_empty_output_and_panics_on_nonempty_write_failure(bool empty)
    {
        var value = empty ? "" : "value";
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){Console.Write(\"" + value + "\");}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var output = new FailingWriter();
        var interpreter = new Interpreter(compilation.Hir!, output: output);
        if (empty) Assert.Equal(0, interpreter.Run());
        else
        {
            var error = Assert.Throws<SharpestPanicException>(() => interpreter.Run());
            Assert.Contains("标准输出写入失败", error.Message);
        }
        Assert.Empty(interpreter.StandardOutput);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_redirected_output_matches_exact_utf8_bytes_without_bom(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "output.exe"), optimize);
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(build.ExecutablePath)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            }
        };
        process.Start();
        using var bytes = new MemoryStream();
        var capture = process.StandardOutput.BaseStream.CopyToAsync(bytes);
        var error = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); throw; }
        await capture;
        Assert.Equal(23, process.ExitCode);
        Assert.Empty(await error);
        Assert.Equal(Encoding.UTF8.GetBytes(Expected), bytes.ToArray());
    }
}
