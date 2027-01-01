using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NumericScalarExportTests
{
    [Theory]
    [InlineData("byte", "i8")]
    [InlineData("sbyte", "i8")]
    [InlineData("short", "i16")]
    [InlineData("ushort", "i16")]
    [InlineData("char", "i16")]
    [InlineData("int", "i32")]
    [InlineData("uint", "i32")]
    [InlineData("long", "i64")]
    [InlineData("ulong", "i64")]
    [InlineData("nint", "i64")]
    [InlineData("nuint", "i64")]
    [InlineData("float", "float")]
    [InlineData("double", "double")]
    public void Scalar_wrapper_preserves_parameter_and_return_width(string type, string llvm)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("scalar.sp",
            $"static class Api {{ public static {type} Run({type} value) => value; }}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("run", "Api.Run")]);
        var wrapper = ir[ir.IndexOf($"define {llvm} @sharpest_export_run", StringComparison.Ordinal)..];
        Assert.StartsWith($"define {llvm} @sharpest_export_run({llvm} %a0)", wrapper);
        Assert.Contains($"call {llvm} @s", wrapper);
        Assert.Contains($"({llvm} %a0)", wrapper);
        Assert.Contains($"ret {llvm} %result", wrapper);
        Assert.DoesNotContain("noalias", wrapper);
    }

    [Theory]
    [InlineData("bool", "")]
    [InlineData("Code", "")]
    [InlineData("Pair", "")]
    [InlineData("int?", "")]
    [InlineData("float[]", "")]
    [InlineData("Span<bool>", "")]
    [InlineData("ReadOnlySpan<Code>", "")]
    [InlineData("ref long", "")]
    [InlineData("in float", "")]
    [InlineData("out Code", "value = (Code)0;")]
    [InlineData("out float?", "value = null;")]
    public void Non_scalar_or_reference_parameters_keep_their_existing_boundary(string type, string body)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", $$"""
            using System;
            enum Code { Zero }
            struct Pair { public int Value; }
            static class Api { public static void Run({{type}} value) { {{body}} } }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Theory]
    [InlineData("bool", "false")]
    [InlineData("Code", "(Code)0")]
    [InlineData("Pair", "default")]
    [InlineData("float?", "null")]
    [InlineData("double[]", "new double[0]")]
    public void Numeric_members_do_not_make_other_return_types_exportable(string type, string value)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", $$"""
            enum Code { Zero }
            struct Pair { public double Value; }
            static class Api { public static {{type}} Run() => {{value}}; }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_scalars_preserve_bits_and_mix_with_stack_arguments_views_and_copyout(bool optimize)
    {
        string[] types = ["byte", "sbyte", "short", "ushort", "char", "int", "uint", "long", "ulong", "nint", "nuint", "float", "double"];
        var identities = string.Join("\n", types.Select((type, i) => $"public static {type} Id{i}({type} value) => value;"));
        var compilation = Compilation.CreateLibrary(new SourceFile("numeric-exports.sp", $$"""
            using System;
            static class Api {
                {{identities}}
                public static long Signed(sbyte a, short b, int c, long d, nint e) => a + (long)b * 257 + (long)c * 65537 + d + (long)e;
                public static ulong Unsigned(byte a, ushort b, char c, uint d, ulong e, nuint f) => (ulong)a ^ ((ulong)b << 8) ^ ((ulong)c << 24) ^ ((ulong)d << 32) ^ e ^ (ulong)f;
                public static double Mixed(double a, int b, float c, uint d, long e, double f, nint g, float h, nuint i, ulong j) => a + b * 2.0 + c * 4.0 + d * 8.0 + e * 16.0 + f * 32.0 + g * 64.0 + h * 128.0 + i * 256.0 + j * 512.0;
                public static double Transform(ReadOnlySpan<int> source, double scale, Span<int> destination, float bias, out int written) {
                    double sum = 0;
                    for (int i = 0; i < source.Length; i++) {
                        int value = (int)(source[i] * scale + bias);
                        destination[i] = value; sum += value;
                    }
                    written = source.Length; return sum;
                }
                public static void Write(double value, out int result) { result = (int)value; }
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var exports = types.Select((_, i) => new NativeExport($"id{i}", $"Api.Id{i}")).ToList();
        exports.AddRange(new[] { "Signed", "Unsigned", "Mixed", "Transform", "Write" }.Select(name => new NativeExport(name, $"Api.{name}")));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "numeric.dll"), exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        var memory = Marshal.AllocHGlobal(48);
        try
        {
            T Load<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
            var bytes = Load<ByteIdentity>("id0");
            foreach (byte value in new byte[] { 0, 127, 128, 255 }) Assert.Equal(value, bytes(value));
            var sbytes = Load<SByteIdentity>("id1");
            foreach (sbyte value in new sbyte[] { -128, -1, 0, 127 }) Assert.Equal(value, sbytes(value));
            var shorts = Load<ShortIdentity>("id2");
            foreach (short value in new short[] { short.MinValue, -1, 0, short.MaxValue }) Assert.Equal(value, shorts(value));
            var ushorts = Load<UShortIdentity>("id3");
            var chars = Load<UShortIdentity>("id4"); // char transports a UTF-16 code unit as uint16_t.
            foreach (ushort value in new ushort[] { 0, 0x7fff, 0x8000, 0xd800, 0xdfff, 0xffff })
            {
                Assert.Equal(value, ushorts(value));
                Assert.Equal(value, chars(value));
            }
            var ints = Load<IntIdentity>("id5");
            foreach (int value in new[] { int.MinValue, -1, 0, int.MaxValue }) Assert.Equal(value, ints(value));
            var uints = Load<UIntIdentity>("id6");
            foreach (uint value in new[] { 0u, 0x80000000u, uint.MaxValue }) Assert.Equal(value, uints(value));
            var longs = Load<LongIdentity>("id7");
            var nints = Load<NIntIdentity>("id9");
            foreach (long value in new[] { long.MinValue, -4294967297L, -1, 0, long.MaxValue })
            {
                Assert.Equal(value, longs(value));
                Assert.Equal((nint)value, nints((nint)value));
            }
            var ulongs = Load<ULongIdentity>("id8");
            var nuints = Load<NUIntIdentity>("id10");
            foreach (ulong value in new[] { 0ul, 4294967297ul, 0x8000000000000000ul, ulong.MaxValue })
            {
                Assert.Equal(value, ulongs(value));
                Assert.Equal((nuint)value, nuints((nuint)value));
            }
            var singles = Load<FloatIdentity>("id11");
            foreach (uint bits in new uint[] { 0, 0x80000000, 1, 0x80000001, 0x3fc00000, 0x7f7fffff, 0x7f800000, 0xff800000, 0x7fc12345, 0xffc12345 })
            {
                float value = BitConverter.Int32BitsToSingle(unchecked((int)bits));
                Assert.Equal(unchecked((int)bits), BitConverter.SingleToInt32Bits(singles(value)));
            }
            var doubles = Load<DoubleIdentity>("id12");
            foreach (ulong bits in new ulong[] { 0, 0x8000000000000000, 1, 0x8000000000000001, 0x3ff8000000000000, 0x7fefffffffffffff, 0x7ff0000000000000, 0xfff0000000000000, 0x7ff8123456789abc, 0xfff8123456789abc })
            {
                double value = BitConverter.Int64BitsToDouble(unchecked((long)bits));
                Assert.Equal(unchecked((long)bits), BitConverter.DoubleToInt64Bits(doubles(value)));
            }
            Assert.Equal(-128L - 32768L * 257 - 2147483648L * 65537 + 4294967297L - 8589934593L,
                Load<Signed>("Signed")(-128, -32768, int.MinValue, 4294967297L, unchecked((nint)(-8589934593L))));
            Assert.Equal(255ul ^ (65535ul << 8) ^ (0xd800ul << 24) ^ (0xfedcba98ul << 32) ^ 0xfedcba9876543210ul ^ 0x8000000100000001ul,
                Load<Unsigned>("Unsigned")(255, 65535, 0xd800, 0xfedcba98, 0xfedcba9876543210, unchecked((nuint)0x8000000100000001ul)));
            Assert.Equal(1.5 - 2 * 2.0 + 3.25 * 4.0 + 4 * 8.0 - 5 * 16.0 + 6.5 * 32.0 - 7 * 64.0 + 8.75 * 128.0 + 9 * 256.0 + 10 * 512.0,
                Load<Mixed>("Mixed")(1.5, -2, 3.25f, 4, -5, 6.5, -7, 8.75f, 9, 10));
            Marshal.Copy(new[] { -4, 2, 10 }, 0, memory, 3);
            for (int offset = 12; offset < 48; offset += 4) Marshal.WriteInt32(memory, offset, 0x12345678);
            Assert.Equal(19.0, Load<Transform>("Transform")(memory, 3, 2.0, memory + 16, 3, 1.0f, memory + 32));
            Assert.Equal(new[] { -7, 5, 21 }, Enumerable.Range(0, 3).Select(i => Marshal.ReadInt32(memory, 16 + 4 * i)));
            Assert.Equal(3, Marshal.ReadInt32(memory, 32));
            Assert.Equal(new[] { -4, 2, 10 }, Enumerable.Range(0, 3).Select(i => Marshal.ReadInt32(memory, 4 * i)));
            foreach (int offset in new[] { 12, 28, 36, 40, 44 }) Assert.Equal(0x12345678, Marshal.ReadInt32(memory, offset));
            Load<Write>("Write")(-17.75, memory + 32);
            Assert.Equal(-17, Marshal.ReadInt32(memory, 32));
        }
        finally { Marshal.FreeHGlobal(memory); NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte ByteIdentity(byte value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate sbyte SByteIdentity(sbyte value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate short ShortIdentity(short value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ushort UShortIdentity(ushort value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IntIdentity(int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint UIntIdentity(uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long LongIdentity(long value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong ULongIdentity(ulong value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint NIntIdentity(nint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint NUIntIdentity(nuint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float FloatIdentity(float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double DoubleIdentity(double value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long Signed(sbyte a, short b, int c, long d, nint e);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong Unsigned(byte a, ushort b, ushort c, uint d, ulong e, nuint f);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double Mixed(double a, int b, float c, uint d, long e, double f, nint g, float h, nuint i, ulong j);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double Transform(nint source, int length, double scale, nint destination, int capacity, float bias, nint written);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Write(double value, nint result);
}
