using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsoleRuntimeTests
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Print(int prefix);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Data();

    [WindowsTheory] [InlineData(true, true)] [InlineData(true, false)]
    public async Task Native_output_paths_preserve_unicode_boundaries_and_partial_writes(bool optimize, bool console)
    {
        // Exercise the emitted runtime with the actual Windows transcoder. A tiny console
        // sink limits every write to three units, without creating a visible window.
        var payloads = Enumerable.Range(1021, 4).Select(prefix => new string('x', prefix) + "😀中\0tail").ToArray();
        var cases = payloads.Select((payload, index) => "if(prefix==" + (1021 + index) + ")Console.Write(" + SymbolDisplay.FormatLiteral(payload, quote: true) + ");");
        var source = "using System;public static class Api{public static int Print(int prefix){" + string.Concat(cases) + "Console.WriteLine();return 42;}}";
        var compilation = Compilation.CreateLibrary(new SourceFile("console.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("print", "Api.Print")]);
        var writeApi = console ? "WriteConsoleW" : "WriteFile";
        ir = ir.Replace("declare dllimport ptr @GetStdHandle(i32)", "")
            .Replace("declare dllimport i32 @GetConsoleMode(ptr, ptr)", "")
            .Replace($"declare dllimport i32 @{writeApi}(ptr, ptr, i32, ptr, ptr)", "")
            + Sink.Replace("CONSOLE_MODE", console ? "1" : "0").Replace("iUNIT", console ? "i16" : "i8").Replace("TEST_WRITE", writeApi);
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "console.obj");
        var libraryPath = Path.Combine(directory.Path, "console.dll");
        NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes);
        var startup = NativeCpuStartup.Emit(objectPath, library: true, optimize);
        var toolchain = NativeToolchain.Discover();
        var arguments = new List<string>
        {
            "/nologo", "/machine:x64", "/dll", "/nodefaultlib", "/opt:ref", "/opt:icf",
            startup is null ? "/noentry" : "/entry:sharpest_dll_entry", $"/out:{libraryPath}", objectPath,
            toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary(),
            "/export:print=sharpest_export_print", "/export:capture=test_capture", "/export:length=test_length", "/export:writes=test_writes"
        };
        if (startup is not null) arguments.Add(startup);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments, TimeSpan.FromSeconds(15));
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        var library = NativeLibrary.Load(libraryPath);
        try
        {
            var print = Marshal.GetDelegateForFunctionPointer<Print>(NativeLibrary.GetExport(library, "print"));
            var capture = Marshal.GetDelegateForFunctionPointer<Data>(NativeLibrary.GetExport(library, "capture"));
            var length = Marshal.GetDelegateForFunctionPointer<Count>(NativeLibrary.GetExport(library, "length"));
            var writes = Marshal.GetDelegateForFunctionPointer<Count>(NativeLibrary.GetExport(library, "writes"));
            var expected = new StringBuilder();
            for (var index = 0; index < payloads.Length; index++)
            {
                Assert.Equal(42, print(1021 + index));
                expected.Append(payloads[index]).Append("\r\n");
            }
            if (console)
            {
                Assert.Equal(expected.Length, length());
                Assert.Equal(expected.ToString(), Marshal.PtrToStringUni(capture(), length()));
            }
            else
            {
                var expectedBytes = Encoding.UTF8.GetBytes(expected.ToString());
                Assert.Equal(expectedBytes.Length, length());
                var actual = new byte[length()];
                Marshal.Copy(capture(), actual, 0, actual.Length);
                Assert.Equal(expectedBytes, actual);
            }
            Assert.True(writes() > payloads.Length * 2, "The sink must actually force partial writes.");
        }
        finally { NativeLibrary.Free(library); }
    }

    private const string Sink = """

        @test_buffer = internal global [8192 x iUNIT] zeroinitializer, align 2
        @test_count = internal global i32 0, align 4
        @test_write_count = internal global i32 0, align 4
        define ptr @GetStdHandle(i32 %kind) {
          ret ptr inttoptr (i64 1 to ptr)
        }
        define i32 @GetConsoleMode(ptr %handle, ptr %mode) {
          store i32 0, ptr %mode, align 4
          ret i32 CONSOLE_MODE
        }
        define i32 @TEST_WRITE(ptr %handle, ptr %data, i32 %length, ptr %written, ptr %reserved) {
        entry:
          %many = icmp ugt i32 %length, 3
          %take = select i1 %many, i32 3, i32 %length
          %base = load i32, ptr @test_count, align 4
          br label %copy
        copy:
          %index = phi i32 [ 0, %entry ], [ %next, %copy ]
          %source = getelementptr iUNIT, ptr %data, i32 %index
          %unit = load iUNIT, ptr %source, align 2
          %position = add i32 %base, %index
          %target = getelementptr [8192 x iUNIT], ptr @test_buffer, i32 0, i32 %position
          store iUNIT %unit, ptr %target, align 2
          %next = add i32 %index, 1
          %done = icmp eq i32 %next, %take
          br i1 %done, label %finish, label %copy
        finish:
          %count = add i32 %base, %take
          store i32 %count, ptr @test_count, align 4
          store i32 %take, ptr %written, align 4
          %calls = load i32, ptr @test_write_count, align 4
          %next_calls = add i32 %calls, 1
          store i32 %next_calls, ptr @test_write_count, align 4
          ret i32 1
        }
        define ptr @test_capture() {
          ret ptr @test_buffer
        }
        define i32 @test_length() {
          %length = load i32, ptr @test_count, align 4
          ret i32 %length
        }
        define i32 @test_writes() {
          %count = load i32, ptr @test_write_count, align 4
          ret i32 %count
        }
        """;
}
