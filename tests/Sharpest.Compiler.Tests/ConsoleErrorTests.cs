using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ConsoleErrorTests
{
    internal const string Source = """
        using System;
        static class Program
        {
            static void Send(bool error, in string text)
            {
                var writer = error ? Console.Error : Console.Out;
                writer.Write(value: text);
                writer.WriteLine();
                writer.WriteLine(int.MinValue);
                writer.WriteLine(uint.MaxValue);
                writer.WriteLine(long.MinValue);
                writer.WriteLine(ulong.MaxValue);
                writer.WriteLine(true);
                writer.WriteLine('中');
            }
            static int Main()
            {
                Console.Write("result:");
                Send(false, "A\0😀");
                Send(true, "错误\0😀");
                return 23;
            }
        }
        """;
    private const string ScalarLines = "-2147483648\r\n4294967295\r\n-9223372036854775808\r\n18446744073709551615\r\nTrue\r\n中\r\n";
    internal const string ExpectedOutput = "result:A\0😀\r\n" + ScalarLines;
    internal const string ExpectedError = "错误\0😀\r\n" + ScalarLines;

    [Fact]
    public void Independent_sinks_and_resource_capture_agree_with_common_csharp()
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var csharpOutput = new StringWriter();
        using var csharpError = new StringWriter();
        Assert.Equal(23, CSharpDifferentialTests.ExecuteCSharp(Source, output: csharpOutput, error: csharpError));
        using var output = new StringWriter();
        using var error = new StringWriter();
        var execution = compilation.InterpretWithResources(output: output, error: error);
        Assert.Equal(23, execution.ExitCode);
        Assert.Equal(ExpectedOutput, execution.StandardOutput);
        Assert.Equal(ExpectedError, execution.StandardError);
        Assert.Equal(execution.StandardOutput, output.ToString());
        Assert.Equal(execution.StandardError, error.ToString());
        Assert.Equal(csharpOutput.ToString(), execution.StandardOutput);
        Assert.Equal(csharpError.ToString(), execution.StandardError);
        Assert.Equal(0, execution.AllocationCount);
        Assert.Equal(0, execution.TotalAllocatedPayloadBytes);
        var ir = compilation.EmitLlvm();
        Assert.Contains("i32 -12, i32 -11", ir);
    }

    [Theory]
    [InlineData("Console.Error", "", "bad\r\n")]
    [InlineData("Console.Out", "bad\r\n", "")]
    public void Temporary_property_receiver_supports_named_string_arguments(string receiver, string expectedOutput, string expectedError)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){" + receiver + ".WriteLine(value: \"bad\");}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(expectedOutput, execution.StandardOutput);
        Assert.Equal(expectedError, execution.StandardError);
        Assert.Equal(0, execution.AllocationCount);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Writer_copy_can_be_stored_in_a_field_and_used_through_a_readonly_borrow(bool error)
    {
        var source = "using System;using Sharpest.IO;struct Holder{public ConsoleWriter Writer;}static class Program{static void Send(in Holder holder,in string text){holder.Writer.WriteLine(text);}static int Main(){var writer=" + (error ? "Console.Error" : "Console.Out") + ";var copy=writer;Holder holder=new(){Writer=copy};Send(in holder,\"borrow\");writer.Write(7);return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(error ? "" : "borrow\r\n7", execution.StandardOutput);
        Assert.Equal(error ? "borrow\r\n7" : "", execution.StandardError);
        Assert.Equal(0, execution.AllocationCount);
        var type = Assert.Single(compilation.Hir!.Types, type => type.FullName == "Sharpest.IO.ConsoleWriter");
        Assert.True(type.IsCopy);
        Assert.Equal(1, TargetLayout.Get(type).Size);
    }

    [Fact]
    public void Explicit_writer_type_is_available_without_a_console_token_and_default_selects_stdout()
    {
        var compilation = FrontendTests.Compile("using Sharpest.IO;static class Program{static T Keep<T>(T value)=>value;static int Main(){ConsoleWriter writer=default;var copy=Keep(writer);copy.WriteLine(42);return 0;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal("42\r\n", execution.StandardOutput);
        Assert.Empty(execution.StandardError);
        Assert.Equal(0, execution.AllocationCount);
    }

    [Fact]
    public void Error_string_is_borrowed_and_overwritten_using_existing_ownership_rules()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){string text=\"A\";text+=\"中😀\";Console.Error.Write(text);Console.Error.WriteLine(text);text=\"done\";return text.ByteLength;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(4, execution.ExitCode);
        Assert.Empty(execution.StandardOutput);
        Assert.Equal("A中😀A中😀\r\n", execution.StandardError);
        Assert.Equal(1, execution.AllocationCount);
        Assert.Equal(1, execution.DropCount);
    }

    private sealed class FailingWriter : StringWriter
    {
        public override void Write(string? value) => throw new IOException("error sink failure");
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Error_sink_skips_empty_writes_and_panics_on_nonempty_failure(bool empty)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){Console.Write(\"out\");Console.Error.Write(\"" + (empty ? "" : "fail") + "\");}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var error = new FailingWriter();
        var interpreter = new Interpreter(compilation.Hir!, error: error);
        if (empty) Assert.Equal(0, interpreter.Run());
        else Assert.Contains("标准错误写入失败", Assert.Throws<SharpestPanicException>(() => interpreter.Run()).Message);
        Assert.Equal("out", interpreter.StandardOutput);
        Assert.Empty(interpreter.StandardError);
    }

    [Fact]
    public void Output_sink_failure_does_not_attempt_the_error_sink()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){Console.Write(\"fail\");Console.Error.Write(\"unreachable\");}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var output = new FailingWriter();
        using var error = new StringWriter();
        var interpreter = new Interpreter(compilation.Hir!, output: output, error: error);
        Assert.Throws<SharpestPanicException>(() => interpreter.Run());
        Assert.Empty(interpreter.StandardOutput);
        Assert.Empty(interpreter.StandardError);
        Assert.Empty(error.ToString());
    }

    [Theory]
    [InlineData("Console.Error=Console.Out;")]
    [InlineData("Console.Error.Write(1.25);")]
    [InlineData("Console.Error.Close();")]
    [InlineData("Console.SetError(Console.Out);")]
    [InlineData("string text=\"owned\";string moved=text;Console.Error.Write(text);")]
    public void Unsupported_stream_apis_and_invalid_ownership_are_diagnosed(string body)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){" + body + "}}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Fact]
    public void Source_writer_cannot_acquire_a_runtime_body_by_matching_type_and_path()
    {
        const string source = "namespace Sharpest.IO{public readonly struct ConsoleWriter{public int Write(int value)=>value+1;}}namespace System{static class Console{public static Sharpest.IO.ConsoleWriter Error=>new();}}static class Program{static int Main()=>System.Console.Error.Write(41);}";
        var compilation = Compilation.Create(new SourceFile("<sharpest-runtime>/Console.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(42, execution.ExitCode);
        Assert.Empty(execution.StandardOutput);
        Assert.Empty(execution.StandardError);
        Assert.DoesNotContain("@WriteFile", compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_stdout_and_stderr_are_separate_and_match_reference(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "streams.exe"), optimize);
        var execution = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10));
        Assert.Equal(23, execution.ExitCode);
        Assert.Equal(ExpectedOutput, execution.StandardOutput);
        Assert.Equal(ExpectedError, execution.StandardError);
    }
}
