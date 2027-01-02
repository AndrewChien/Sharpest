using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsoleInputRuntimeTests
{
    [WindowsTheory] [InlineData(1)] [InlineData(1024)]
    public async Task Console_utf16_chunks_preserve_surrogate_pairs_and_line_boundaries(int limit)
    {
        var first = new string('x', 1023) + "😀中";
        var input = first + "\r\n\ntail";
        var source = "using System;static class Program{static int Main(){string a=Console.ReadLine()??\"bad\";string b=Console.ReadLine()??\"bad\";string c=Console.ReadLine()??\"bad\";string? d=Console.ReadLine();return a==\"" + first + "\"&&b==\"\"&&c==\"tail\"&&d is null?42:1;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm()
            .Replace("declare dllimport ptr @GetStdHandle(i32)", "")
            .Replace("declare dllimport i32 @GetConsoleMode(ptr, ptr)", "")
            .Replace("declare dllimport i32 @ReadConsoleW(ptr, ptr, i32, ptr, ptr)", "");
        var units = string.Join(", ", input.Select(unit => "i16 " + (int)unit));
        ir += Sink.Replace("INPUT_LENGTH", input.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("INPUT_UNITS", units).Replace("CHUNK_LIMIT", limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "console-input.obj");
        var executable = Path.Combine(directory.Path, "console-input.exe");
        NativeLlvm.EmitObject(ir, objectPath, optimize: true, compilation.Lir!.LayoutTypes);
        var startup = NativeCpuStartup.Emit(objectPath, library: false, optimize: true);
        var toolchain = NativeToolchain.Discover();
        var arguments = new List<string>
        {
            "/nologo", "/machine:x64", "/subsystem:console", "/nodefaultlib", "/opt:ref", "/opt:icf",
            startup is null ? "/entry:sharpest_entry" : "/entry:sharpest_runtime_entry",
            $"/out:{executable}", objectPath, toolchain.Kernel32Path,
            toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary()
        };
        if (startup is not null) arguments.Add(startup);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments, TimeSpan.FromSeconds(15));
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        var result = await ProcessRunner.RunAsync(executable, [], TimeSpan.FromSeconds(10));
        Assert.Equal(42, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    private const string Sink = """

        @test_input = internal constant [INPUT_LENGTH x i16] [INPUT_UNITS], align 2
        @test_position = internal global i32 0, align 4
        define ptr @GetStdHandle(i32 %kind) {
          ret ptr inttoptr (i64 1 to ptr)
        }
        define i32 @GetConsoleMode(ptr %handle, ptr %mode) {
          store i32 0, ptr %mode, align 4
          ret i32 1
        }
        define i32 @ReadConsoleW(ptr %handle, ptr %destination, i32 %requested, ptr %count, ptr %control) {
          %position = load i32, ptr @test_position, align 4
          %remaining = sub i32 INPUT_LENGTH, %position
          %large = icmp ugt i32 %remaining, CHUNK_LIMIT
          %take = select i1 %large, i32 CHUNK_LIMIT, i32 %remaining
          %source = getelementptr [INPUT_LENGTH x i16], ptr @test_input, i32 0, i32 %position
          %wide = zext i32 %take to i64
          %bytes = mul i64 %wide, 2
          call void @llvm.memcpy.p0.p0.i64(ptr %destination, ptr %source, i64 %bytes, i1 false)
          %next = add i32 %position, %take
          store i32 %next, ptr @test_position, align 4
          store i32 %take, ptr %count, align 4
          ret i32 1
        }
        """;
}
