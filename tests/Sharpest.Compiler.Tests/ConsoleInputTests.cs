using System.Diagnostics;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ConsoleInputTests
{
    internal const string Source = """
        using System;
        static class Program
        {
            static int Main(string[] args)
            {
                int count = 0;
                while (true)
                {
                    string? line = Console.ReadLine();
                    if (line is null) break;
                    string text = line ?? "";
                    Console.WriteLine(text);
                    count++;
                }
                return count;
            }
        }
        """;

    [Theory]
    [InlineData("", "", 0, 0, 0)]
    [InlineData("\n", "\r\n", 1, 0, 0)]
    [InlineData("\r", "\r\n", 1, 0, 0)]
    [InlineData("\r\n", "\r\n", 1, 0, 0)]
    [InlineData("a\nb\rc\r\nd", "a\r\nb\r\nc\r\nd\r\n", 4, 4, 32)]
    [InlineData("\r\n\r\r\n\n", "\r\n\r\n\r\n\r\n", 4, 0, 0)]
    [InlineData("中😀\0tail\nlast", "中😀\0tail\r\nlast\r\n", 2, 2, 20)]
    [InlineData("\uFEFFbom\n\u001A", "\uFEFFbom\r\n\u001A\r\n", 2, 2, 16)]
    public void Lines_match_common_csharp_and_owned_strings_are_cleaned(string text, string expected, int count, int allocations, int allocatedBytes)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var csharpOutput = new StringWriter();
        using var csharpInput = new StringReader(text);
        Assert.Equal(count, CSharpDifferentialTests.ExecuteCSharp(Source, programArguments: [], output: csharpOutput, input: csharpInput));
        using var input = new StringReader(text);
        var result = compilation.InterpretWithResources(input: input);
        Assert.Equal(count, result.ExitCode);
        Assert.Equal(expected, result.StandardOutput);
        Assert.Equal(csharpOutput.ToString(), result.StandardOutput);
        Assert.Empty(result.StandardError);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(allocatedBytes, result.TotalAllocatedPayloadBytes);
    }

    [Fact]
    public void Omitted_host_input_is_eof_and_method_groups_use_the_nullable_result()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){Func<string?> read=Console.ReadLine;string? line=read();return line is null?7:0;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(7, execution.ExitCode);
        Assert.Equal(0, execution.AllocationCount);
    }

    [Fact]
    public void Returned_line_can_be_moved_overwritten_and_borrowed()
    {
        const string source = "using System;static class Program{static int Main(){string text=Console.ReadLine()??\"fallback\";Console.Error.Write(text);string copy=text;text=Console.ReadLine()??\"\";Console.Write(copy);Console.Write(text);return text.ByteLength;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var input = new StringReader("first\n中😀");
        var result = compilation.InterpretWithResources(input: input);
        Assert.Equal(7, result.ExitCode);
        Assert.Equal("first中😀", result.StandardOutput);
        Assert.Equal("first", result.StandardError);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
    }

    [Fact]
    public void Reference_tracks_long_line_growth_and_does_not_expose_spare_bytes()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){string text=Console.ReadLine()??\"\";text+=\"!\";Console.Write(text);return text.ByteLength;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var input = new StringReader(new string('x', 5000));
        var result = compilation.InterpretWithResources(input: input);
        Assert.Equal(5001, result.ExitCode);
        Assert.Equal(new string('x', 5000) + "!", result.StandardOutput);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        Assert.Equal(4096, result.TotalAllocatedPayloadBytes);
        Assert.Equal(1, result.ReallocationCount);
        Assert.Equal(8192, result.TotalReallocatedPayloadBytes);
    }

    private sealed class FailingReader : TextReader
    {
        public override string? ReadLine() => throw new IOException("read failure");
    }

    [Fact]
    public void Input_failure_panics_without_writing_a_result()
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var input = new FailingReader();
        var interpreter = new Interpreter(compilation.Hir!, input: input);
        Assert.Contains("标准输入读取失败", Assert.Throws<SharpestPanicException>(() => interpreter.Run()).Message);
        Assert.Empty(interpreter.StandardOutput);
        Assert.Empty(interpreter.StandardError);
    }

    [Theory] [InlineData(0xD800)] [InlineData(0xDC00)]
    public void Host_input_rejects_unpaired_utf16(int codeUnit)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var input = new StringReader(new string((char)codeUnit, 1));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret(input: input));
    }

    [Theory]
    [InlineData("Console.ReadLine(1);")]
    [InlineData("Console.Read();")]
    [InlineData("Console.In.ReadLine();")]
    [InlineData("string? line=Console.ReadLine();string? moved=line;return line is null?0:1;")]
    public void Unsupported_shapes_and_use_after_move_are_diagnosed(string body)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static int Main(){" + body + "return 0;}}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Fact]
    public void Output_only_modules_do_not_acquire_an_input_buffer()
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){Console.Error.WriteLine(7);}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.DoesNotContain("@sharpest_input_buffer", ir);
        Assert.DoesNotContain("@ReadFile", ir);
        Assert.DoesNotContain("@ReadConsoleW", ir);
    }

    [Fact]
    public void Source_console_readline_cannot_acquire_a_runtime_effect_by_matching_the_path()
    {
        const string source = "namespace System{static class Console{public static string? ReadLine()=>\"own\";}}static class Program{static int Main(){string text=System.Console.ReadLine()??\"\";return text.ByteLength;}}";
        var compilation = Compilation.Create(new SourceFile("<sharpest-runtime>/Console.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(3, compilation.Interpret());
        Assert.DoesNotContain("@ReadFile", compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_redirected_lines_preserve_buffer_edges_and_reject_invalid_utf8(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "input.exe"), optimize);
        var cases = new[] { "", "\n\r\n", "a\rb\r\nc\n中😀\0tail", new string('x', 4095) + "\r\n" + new string('y', 4095) + "😀中\nlast", "\uFEFFbom\n\u001A" };
        foreach (var text in cases)
        {
            using var input = new StringReader(text);
            var expected = compilation.InterpretWithResources(input: input);
            var result = await RunWithInput(build.ExecutablePath, [], Encoding.UTF8.GetBytes(text));
            Assert.Equal(expected.ExitCode, result.ExitCode);
            Assert.Equal(expected.StandardOutput, result.StandardOutput);
            Assert.Empty(result.StandardError);
        }
        foreach (var invalid in new byte[][] { [0x80], [0xC0, 0x80], [0xE2, 0x82], [0xED, 0xA0, 0x80], [0xF4, 0x90, 0x80, 0x80] })
        {
            var result = await RunWithInput(build.ExecutablePath, [], invalid);
            Assert.Equal(70, result.ExitCode);
            Assert.Empty(result.StandardOutput);
        }
    }

    internal static async Task<ProcessResult> RunWithInput(string executable, string[] arguments, byte[] input)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var outputBytes = new MemoryStream();
        var stdout = process.StandardOutput.BaseStream.CopyToAsync(outputBytes, cancellation.Token);
        var stderr = process.StandardError.ReadToEndAsync(cancellation.Token);
        async Task Send()
        {
            try { await process.StandardInput.BaseStream.WriteAsync(input, cancellation.Token); }
            catch (IOException) { /* A target may reject input and exit before consuming it. */ }
            finally { process.StandardInput.Close(); }
        }
        var send = Send();
        try { await Task.WhenAll(process.WaitForExitAsync(cancellation.Token), send); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("Console input test exceeded 15 seconds.");
        }
        await stdout;
        return new(process.ExitCode, Encoding.UTF8.GetString(outputBytes.ToArray()), await stderr);
    }
}
