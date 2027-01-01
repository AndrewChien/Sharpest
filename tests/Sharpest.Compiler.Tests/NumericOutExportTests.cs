using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NumericOutExportTests
{
    private static readonly (string Name, int Size, string Llvm)[] Types =
    [
        ("byte", 1, "i8"), ("sbyte", 1, "i8"), ("short", 2, "i16"), ("ushort", 2, "i16"), ("char", 2, "i16"),
        ("int", 4, "i32"), ("uint", 4, "i32"), ("long", 8, "i64"), ("ulong", 8, "i64"),
        ("nint", 8, "i64"), ("nuint", 8, "i64"), ("float", 4, "float"), ("double", 8, "double")
    ];

    public static IEnumerable<object[]> OutCases() => Types.Select(type => new object[] { type.Name, type.Size, type.Llvm });

    [Theory]
    [MemberData(nameof(OutCases))]
    public void Numeric_outputs_use_typed_private_slots_and_copy_after_the_call(string type, int size, string llvm)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("out.sp",
            $"static class Api {{ public static {type} Run({type} value, out {type} output) {{ output = value; return value; }} }}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("run", "Api.Run")]);
        var wrapper = ir[ir.IndexOf($"define {llvm} @sharpest_export_run", StringComparison.Ordinal)..];
        Assert.StartsWith($"define {llvm} @sharpest_export_run({llvm} %a0, ptr %a1)", wrapper);
        Assert.Contains($"%a1_output = alloca {llvm}, align {size}", wrapper);
        Assert.Contains($"and i64 %a1_address, {size - 1}", wrapper);
        Assert.Contains("icmp eq ptr %a1, null", wrapper);
        Assert.Contains($"%a1_value = load {llvm}, ptr %a1_output, align {size}", wrapper);
        Assert.Contains($"store {llvm} %a1_value, ptr %a1, align {size}", wrapper);
        Assert.DoesNotContain($"load {llvm}, ptr %a1,", wrapper);
        Assert.DoesNotContain("noalias", wrapper);
        Assert.DoesNotContain("@HeapAlloc", ir);
        Assert.True(wrapper.IndexOf("%result = call", StringComparison.Ordinal) < wrapper.IndexOf($"store {llvm} %a1_value", StringComparison.Ordinal));
        Assert.Contains($"ret {llvm} %result", wrapper);
    }

    [Theory]
    [InlineData("out bool", "value = false;")]
    [InlineData("out Code", "value = (Code)0;")]
    [InlineData("out long?", "value = null;")]
    [InlineData("out Pair", "value = default;")]
    [InlineData("out double[]", "value = new double[0];")]
    [InlineData("out string", "value = \"\";")]
    [InlineData("ref double", "")]
    [InlineData("in long", "")]
    public void Non_numeric_outputs_and_other_reference_modes_remain_rejected(string parameter, string body)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", $$"""
            enum Code { Zero }
            struct Pair { public double Value; }
            static class Api { public static void Run({{parameter}} value) { {{body}} } }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Theory]
    [InlineData("float")]
    [InlineData("double")]
    [InlineData("ulong")]
    public void Numeric_outputs_still_require_assignment_on_every_normal_return(string type)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            $"static class Api {{ public static int Run(int n, out {type} value) {{ if(n > 0) {{ value = 1; return 1; }} return 0; }} }}"));
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_numeric_outputs_preserve_bits_and_ordered_aliases_and_validate_all_pointers(bool optimize)
    {
        var pairs = string.Join("\n", Types.Select((type, i) => $$"""
            public static int Pair{{i}}(ReadOnlySpan<{{type.Name}}> data, out {{type.Name}} first, out {{type.Name}} last) {
                first = default; last = default;
                if (data.Length == 0) return 0;
                first = data[0]; last = data[data.Length - 1]; return data.Length;
            }
            """));
        var compilation = Compilation.CreateLibrary(new SourceFile("numeric-out.sp", $$"""
            using System;
            static class Api {
                {{pairs}}
                public static double Mixed(ReadOnlySpan<double> data, out double sum, float scale, out ulong marker,
                    out byte low, out short signed, out char unit, out float rounded, out double last) {
                    double total = 0;
                    foreach(double value in data) total += value;
                    sum = total * scale; marker = ulong.MaxValue; low = 0x5a; signed = -12345; unit = '\ud800';
                    rounded = (float)sum; last = data[0]; return sum + last;
                }
                public static void Set(out double value) { value = double.NegativeInfinity; }
                public static int Late(ReadOnlySpan<double> data, out double first, out short second, out float third, out byte fourth) {
                    first = data[0]; second = 7; third = 3; fourth = 9; return 1;
                }
                public static int Unused(out double first, out ushort second, out byte third) { first = 1; second = 2; third = 3; return 7; }
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var exports = Types.Select((_, i) => new NativeExport($"pair{i}", $"Api.Pair{i}")).ToList();
        exports.AddRange(new[] { "Mixed", "Set", "Late", "Unused" }.Select(name => new NativeExport(name.ToLowerInvariant(), $"Api.{name}")));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "outputs.dll"), exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        var memory = Marshal.AllocHGlobal(128);
        try
        {
            T Load<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
            byte[] Snapshot() { var bytes = new byte[128]; Marshal.Copy(memory, bytes, 0, bytes.Length); return bytes; }
            for (int i = 0; i < Types.Length; i++)
            {
                int size = Types[i].Size;
                ulong[] bits = size switch
                {
                    1 => [0x80, 0xff, 0, 0x7f],
                    2 => [0x8000, 0xffff, 0xd800, 0xdfff],
                    4 => [0x80000000, 0x7fc12345, 0x7f800000, 0xff800000, 1, 0x80000001, 0xffffffff, 0],
                    _ => [0x8000000000000000, 0x7ff8123456789abc, 0x7ff0000000000000, 0xfff0000000000000, 1, 0x8000000000000001, 0xffffffffffffffff, 0]
                };
                var pair = Load<Pair>($"pair{i}");
                for (int at = 0; at < bits.Length; at += 2)
                {
                    byte[] input = bits[at..(at + 2)].SelectMany(value => BitConverter.GetBytes(value).Take(size)).ToArray();
                    var initial = Enumerable.Repeat((byte)0xcc, 128).ToArray();
                    input.CopyTo(initial, 16);
                    Marshal.Copy(initial, 0, memory, initial.Length);
                    Assert.Equal(2, pair(memory + 16, 2, memory + 48, memory + 64));
                    var expected = (byte[])initial.Clone();
                    input[..size].CopyTo(expected, 48); input[size..].CopyTo(expected, 64);
                    Assert.Equal(expected, Snapshot());
                    if (at != 0) continue;
                    foreach (var (first, last) in new[] { (48, 48), (16 + size, 64) })
                    {
                        Marshal.Copy(initial, 0, memory, initial.Length);
                        Assert.Equal(2, pair(memory + 16, 2, memory + first, memory + last));
                        expected = (byte[])initial.Clone();
                        input[..size].CopyTo(expected, first); input[size..].CopyTo(expected, last);
                        Assert.Equal(expected, Snapshot());
                    }
                }
                var empty = Enumerable.Repeat((byte)0xcc, 128).ToArray();
                Marshal.Copy(empty, 0, memory, empty.Length);
                Assert.Equal(0, pair(0, 0, memory + 48, memory + 64));
                Array.Clear(empty, 48, size); Array.Clear(empty, 64, size);
                Assert.Equal(empty, Snapshot());
            }
            var mixed = Load<Mixed>("mixed");
            foreach (bool alias in new[] { false, true })
            {
                var initial = Enumerable.Repeat((byte)0xcc, 128).ToArray();
                new double[] { 1.5, -2, 3 }.SelectMany(BitConverter.GetBytes).ToArray().CopyTo(initial, 16);
                Marshal.Copy(initial, 0, memory, initial.Length);
                int sum = alias ? 16 : 48, marker = 64, low = alias ? 64 : 80, signed = alias ? 66 : 82;
                int unit = alias ? 70 : 84, rounded = alias ? 68 : 88, last = alias ? 72 : 96;
                Assert.Equal(6.5, mixed(memory + 16, 3, memory + sum, 2f, memory + marker, memory + low,
                    memory + signed, memory + unit, memory + rounded, memory + last));
                var expected = (byte[])initial.Clone();
                BitConverter.GetBytes(5.0).CopyTo(expected, sum);
                BitConverter.GetBytes(ulong.MaxValue).CopyTo(expected, marker);
                expected[low] = 0x5a;
                BitConverter.GetBytes((short)-12345).CopyTo(expected, signed);
                BitConverter.GetBytes((ushort)0xd800).CopyTo(expected, unit);
                BitConverter.GetBytes(5f).CopyTo(expected, rounded);
                BitConverter.GetBytes(1.5).CopyTo(expected, last);
                Assert.Equal(expected, Snapshot());
            }
            Load<Set>("set")(memory + 104);
            Assert.Equal(BitConverter.DoubleToInt64Bits(double.NegativeInfinity), Marshal.ReadInt64(memory, 104));
        }
        finally { Marshal.FreeHGlobal(memory); NativeLibrary.Free(module); }

        string Ptr(long address) => $"ptr inttoptr(i64 {address} to ptr)";
        var cases = new (string Name, string Function, string Signature, string Arguments)[]
        {
            ("null-byte", "late", "ptr,i32,ptr,ptr,ptr,ptr", $"{Ptr(4096)},i32 1,{Ptr(8192)},{Ptr(12288)},{Ptr(16384)},ptr null"),
            ("unaligned-double", "late", "ptr,i32,ptr,ptr,ptr,ptr", $"{Ptr(4096)},i32 1,{Ptr(8196)},{Ptr(12288)},{Ptr(16384)},{Ptr(20480)}"),
            ("unaligned-short", "late", "ptr,i32,ptr,ptr,ptr,ptr", $"{Ptr(4096)},i32 1,{Ptr(8192)},{Ptr(12289)},{Ptr(16384)},{Ptr(20480)}"),
            ("unaligned-float", "late", "ptr,i32,ptr,ptr,ptr,ptr", $"{Ptr(4096)},i32 1,{Ptr(8192)},{Ptr(12288)},{Ptr(16386)},{Ptr(20480)}"),
            ("null-double", "late", "ptr,i32,ptr,ptr,ptr,ptr", $"{Ptr(4096)},i32 1,ptr null,{Ptr(12288)},{Ptr(16384)},{Ptr(20480)}"),
            ("unused-late-null-byte", "unused", "ptr,ptr,ptr", $"{Ptr(8192)},{Ptr(12288)},ptr null")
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Pair(nint data, int length, nint first, nint last);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double Mixed(nint data, int length, nint sum, float scale, nint marker, nint low, nint signed, nint unit, nint rounded, nint last);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Set(nint value);
}
