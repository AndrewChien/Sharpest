using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NumericBufferExportTests
{
    private static readonly (string Name, int Size)[] Elements =
    [
        ("byte", 1), ("sbyte", 1), ("short", 2), ("ushort", 2), ("char", 2),
        ("int", 4), ("uint", 4), ("long", 8), ("ulong", 8), ("nint", 8), ("nuint", 8),
        ("float", 4), ("double", 8)
    ];

    public static IEnumerable<object[]> ViewCases() => Elements.SelectMany(element =>
        new[] { new object[] { element.Name, element.Size, false }, new object[] { element.Name, element.Size, true } });

    [Theory]
    [MemberData(nameof(ViewCases))]
    public void Numeric_views_use_element_alignment_and_full_width_ranges_before_the_body(string type, int size, bool readOnly)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("numeric-buffer.sp",
            $"using System; static class Api {{ public static int Run({(readOnly ? "ReadOnlySpan" : "Span")}<{type}> data) => data.Length; }}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("run", "Api.Run")]);
        var wrapper = ir[ir.IndexOf("define i32 @sharpest_export_run", StringComparison.Ordinal)..];
        Assert.StartsWith("define i32 @sharpest_export_run(ptr %a0_data, i32 %a0_length)", wrapper);
        Assert.Contains("icmp slt i32 %a0_length, 0", wrapper);
        Assert.Contains("icmp eq ptr %a0_data, null", wrapper);
        if (size > 1) Assert.Contains($"and i64 %a0_address, {size - 1}", wrapper);
        else Assert.DoesNotContain("%a0_unaligned", wrapper);
        bool legacyReadOnly = readOnly && type is "byte" or "char";
        if (legacyReadOnly) Assert.DoesNotContain("%a0_range_start", wrapper);
        else
        {
            Assert.Contains("zext i32 %a0_length to i64", wrapper);
            Assert.Contains($"mul i64 %a0_range_length, {size}", wrapper);
            Assert.Contains("icmp ult i64 %a0_range_end, %a0_range_start", wrapper);
            Assert.True(wrapper.IndexOf("%a0_range_invalid", StringComparison.Ordinal) < wrapper.IndexOf("label %invalid", StringComparison.Ordinal));
        }
        Assert.True(wrapper.IndexOf("valid:", StringComparison.Ordinal) < wrapper.IndexOf("insertvalue", StringComparison.Ordinal));
        Assert.DoesNotContain("noalias", wrapper);
        Assert.DoesNotContain("@HeapAlloc", ir);
    }

    [Theory]
    [InlineData("Span<bool>")]
    [InlineData("ReadOnlySpan<Code>")]
    [InlineData("Span<Pair>")]
    [InlineData("ReadOnlySpan<long?>")]
    [InlineData("long[]")]
    public void Other_elements_and_owned_arrays_still_require_an_explicit_future_ABI(string type)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", $$"""
            using System;
            enum Code { Zero }
            struct Pair { public double Value; }
            static class Api { public static int Run({{type}} data) => data.Length; }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Theory]
    [InlineData("in", "Span<float>")]
    [InlineData("ref", "Span<double>")]
    [InlineData("out", "Span<ulong>")]
    [InlineData("in", "ReadOnlySpan<short>")]
    [InlineData("ref", "ReadOnlySpan<nint>")]
    [InlineData("out", "ReadOnlySpan<uint>")]
    public void View_handles_are_passed_by_value_only(string mode, string type)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            $"using System; static class Api {{ public static int Run({mode} {type} data) => 0; }}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3013");
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_numeric_buffers_copy_all_bits_compute_and_reject_bad_descriptors_before_access(bool optimize)
    {
        var copies = string.Join("\n", Elements.Select((element, index) => $$"""
            public static int Copy{{index}}(ReadOnlySpan<{{element.Name}}> source, Span<{{element.Name}}> destination, out int written) {
                written = 0;
                if (destination.Length < source.Length) return 0;
                source.CopyTo(destination); written = source.Length; return 1;
            }
            """));
        var compilation = Compilation.CreateLibrary(new SourceFile("numeric-buffer.sp", $$"""
            using System;
            static class Api {
                {{copies}}
                public static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<double> b, double scale, out int used) {
                    double sum = 0;
                    for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
                    used = a.Length; return sum * scale;
                }
                public static long Shared(ReadOnlySpan<long> a, ReadOnlySpan<ulong> b) => a[0] + (long)b[0];
                public static int Reject(ReadOnlySpan<long> a, Span<double> b, ReadOnlySpan<short> c, out int written) {
                    written = 7; b[0] = a[0]; return c[0];
                }
                public static int Floats(ReadOnlySpan<float> a, ReadOnlySpan<float> b) => (int)(a[0] + b[0]);
                public static int Longs(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => (int)a[0] + (int)b[0];
                public static int Sbytes(ReadOnlySpan<sbyte> a) => a[0];
                public static int Unused(ReadOnlySpan<sbyte> a) => 17;
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var exports = Elements.Select((_, i) => new NativeExport($"copy{i}", $"Api.Copy{i}")).ToList();
        exports.AddRange(new[] { "Dot", "Shared", "Reject", "Floats", "Longs", "Sbytes", "Unused" }.Select(name => new NativeExport(name.ToLowerInvariant(), $"Api.{name}")));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "buffers.dll"), exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        var memory = Marshal.AllocHGlobal(1024);
        try
        {
            T Load<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
            byte[] Snapshot() { var bytes = new byte[1024]; Marshal.Copy(memory, bytes, 0, bytes.Length); return bytes; }
            for (int index = 0; index < Elements.Length; index++)
            {
                int size = Elements[index].Size;
                ulong[] values = size switch
                {
                    1 => [0, 0x80, 0xff],
                    2 => [0, 0x8000, 0xffff, 0xd800, 0xdfff],
                    4 => [0, 0x80000000, 0xffffffff, 0x7f800000, 0xff800000, 0x7fc12345, 1, 0x80000001],
                    _ => [0, 0x8000000000000000, 0xffffffffffffffff, 0x7ff0000000000000, 0xfff0000000000000, 0x7ff8123456789abc, 1, 0x8000000000000001]
                };
                byte[] input = values.SelectMany(value => BitConverter.GetBytes(value).Take(size)).ToArray();
                var initial = Enumerable.Repeat((byte)0xcc, 1024).ToArray();
                input.CopyTo(initial, 16);
                var copy = Load<Copy>($"copy{index}");
                foreach (int destination in new[] { 256, 16 + input.Length })
                {
                    Marshal.Copy(initial, 0, memory, initial.Length);
                    Assert.Equal(1, copy(memory + 16, values.Length, memory + destination, values.Length, memory + 512));
                    var expected = (byte[])initial.Clone();
                    input.CopyTo(expected, destination);
                    BitConverter.GetBytes(values.Length).CopyTo(expected, 512);
                    Assert.Equal(expected, Snapshot());
                }
                Marshal.Copy(initial, 0, memory, initial.Length);
                Assert.Equal(0, copy(memory + 16, values.Length, memory + 256, values.Length - 1, memory + 512));
                var failure = (byte[])initial.Clone();
                BitConverter.GetBytes(0).CopyTo(failure, 512);
                Assert.Equal(failure, Snapshot());
                Assert.Equal(1, copy(0, 0, 0, 0, memory + 512));
                Assert.Equal(failure, Snapshot());
                Marshal.Copy(initial, 0, memory, initial.Length);
                Assert.Equal(1, copy(memory + 16, values.Length, memory + 256, values.Length, memory + 16));
                var aliasedOutput = (byte[])initial.Clone();
                input.CopyTo(aliasedOutput, 256);
                BitConverter.GetBytes(values.Length).CopyTo(aliasedOutput, 16);
                Assert.Equal(aliasedOutput, Snapshot());
            }
            Marshal.Copy(new float[] { 1.5f, -2f, 3f }, 0, memory + 16, 3);
            Marshal.Copy(new double[] { 2, -4, 0.5 }, 0, memory + 256, 3);
            Assert.Equal(25.0, Load<Dot>("dot")(memory + 16, 3, memory + 256, 3, 2.0, memory + 512));
            Assert.Equal(3, Marshal.ReadInt32(memory, 512));
            Marshal.WriteInt64(memory, 16, 7);
            Assert.Equal(14, Load<Shared>("shared")(memory + 16, 1, memory + 16, 1));
        }
        finally { Marshal.FreeHGlobal(memory); NativeLibrary.Free(module); }

        string pointer(long address) => $"ptr inttoptr(i64 {address} to ptr)";
        var cases = new (string Name, string Function, string Signature, string Arguments)[]
        {
            ("null-long", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"ptr null,i32 1,{pointer(8192)},i32 1,{pointer(12288)},i32 1,{pointer(16384)}"),
            ("unaligned-empty-double", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"{pointer(4096)},i32 1,{pointer(8194)},i32 0,{pointer(12288)},i32 1,{pointer(16384)}"),
            ("unaligned-short", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"{pointer(4096)},i32 1,{pointer(8192)},i32 1,{pointer(12289)},i32 1,{pointer(16384)}"),
            ("unaligned-empty-float", "floats", "ptr,i32,ptr,i32", $"{pointer(4096)},i32 1,{pointer(8194)},i32 0"),
            ("readonly-long-wrap", "longs", "ptr,i32,ptr,i32", $"{pointer(4096)},i32 1,{pointer(-8)},i32 2"),
            ("negative-short-length", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"{pointer(4096)},i32 1,{pointer(8192)},i32 1,{pointer(12288)},i32 -1,{pointer(16384)}"),
            ("long-double-overlap", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"{pointer(4096)},i32 2,{pointer(4104)},i32 1,{pointer(12288)},i32 1,{pointer(16384)}"),
            ("double-short-overlap", "reject", "ptr,i32,ptr,i32,ptr,i32,ptr", $"{pointer(4096)},i32 1,{pointer(8192)},i32 1,{pointer(8198)},i32 1,{pointer(16384)}"),
            ("sbyte-wrap", "sbytes", "ptr,i32", $"{pointer(-1)},i32 2"),
            ("unused-sbyte-wrap", "unused", "ptr,i32", $"{pointer(-1)},i32 2")
        };
        var toolchain = NativeToolchain.Discover();
        foreach (var item in cases)
        {
            var driver = $$"""
                target triple = "x86_64-pc-windows-msvc"
                declare dllimport i32 @{{item.Function}}({{item.Signature}})
                declare dllimport void @ExitProcess(i32) noreturn
                define void @ffi_probe() {
                  %result = call i32 @{{item.Function}}({{item.Arguments}})
                  call void @ExitProcess(i32 99)
                  unreachable
                }
                """;
            var obj = Path.Combine(directory.Path, item.Name + ".obj");
            var exe = Path.Combine(directory.Path, item.Name + ".exe");
            NativeLlvm.EmitObject(driver, obj, optimize);
            var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,
                ["/nologo", "/machine:x64", "/entry:ffi_probe", "/subsystem:console", "/nodefaultlib", $"/out:{exe}", obj, Path.ChangeExtension(built.LibraryPath, ".lib"), toolchain.Kernel32Path],
                timeout: TimeSpan.FromSeconds(10));
            Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
            var result = await ProcessRunner.RunAsync(exe, [], timeout: TimeSpan.FromSeconds(10));
            Assert.True(result.ExitCode == 70, $"{item.Name}: expected panic 70, got {result.ExitCode}. {result.StandardOutput}{result.StandardError}");
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Copy(nint source, int length, nint destination, int capacity, nint written);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double Dot(nint a, int aLength, nint b, int bLength, double scale, nint used);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long Shared(nint a, int aLength, nint b, int bLength);
}
