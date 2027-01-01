using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BitConverterTests
{
    private static string Source(string body, string members = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Shared()
    {
        yield return ["signed32", Source("return BitConverter.SingleToInt32Bits(1f)==0x3f800000&&BitConverter.Int32BitsToSingle(0x3f800000)==1f?7:1;")];
        yield return ["unsigned32", Source("return BitConverter.SingleToUInt32Bits(-1f)==0xbf800000u&&BitConverter.UInt32BitsToSingle(0xbf800000u)==-1f?7:1;")];
        yield return ["signed64", Source("return BitConverter.DoubleToInt64Bits(1d)==0x3ff0000000000000L&&BitConverter.Int64BitsToDouble(0x3ff0000000000000L)==1d?7:1;")];
        yield return ["unsigned64", Source("return BitConverter.DoubleToUInt64Bits(-1d)==0xbff0000000000000UL&&BitConverter.UInt64BitsToDouble(0xbff0000000000000UL)==-1d?7:1;")];
        yield return ["zero_signs", Source("return BitConverter.SingleToInt32Bits(0f)==0&&BitConverter.SingleToInt32Bits(-0.0f)==int.MinValue&&BitConverter.DoubleToInt64Bits(-0.0d)==long.MinValue&&double.IsNegative(BitConverter.Int64BitsToDouble(long.MinValue))?7:1;")];
        yield return ["subnormals", Source("return BitConverter.Int32BitsToSingle(1)==float.Epsilon&&BitConverter.SingleToUInt32Bits(-float.Epsilon)==0x80000001u&&BitConverter.UInt64BitsToDouble(1)==double.Epsilon&&BitConverter.DoubleToInt64Bits(-double.Epsilon)==unchecked((long)0x8000000000000001UL)?7:1;")];
        yield return ["infinities", Source("return BitConverter.SingleToUInt32Bits(float.PositiveInfinity)==0x7f800000u&&BitConverter.UInt32BitsToSingle(0xff800000u)==float.NegativeInfinity&&BitConverter.DoubleToUInt64Bits(double.NegativeInfinity)==0xfff0000000000000UL&&BitConverter.Int64BitsToDouble(0x7ff0000000000000L)==double.PositiveInfinity?7:1;")];
        foreach (var bits in new uint[] { 0x7fc12345, 0xffc12345, 0x7f800123, 0xff800123 })
            yield return [$"nan32_{bits:x}", Source($"float value=BitConverter.UInt32BitsToSingle(Bits());return BitConverter.SingleToUInt32Bits(value)==0x{bits:x}u&&unchecked((uint)BitConverter.SingleToInt32Bits(value))==0x{bits:x}u&&float.IsNaN(value)?7:1;", $"[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static uint Bits()=>0x{bits:x}u;")];
        foreach (var bits in new ulong[] { 0x7ff8123456789abc, 0xfff8123456789abc, 0x7ff0000000000123, 0xfff0000000000123 })
            yield return [$"nan64_{bits:x}", Source($"double value=BitConverter.UInt64BitsToDouble(Bits());return BitConverter.DoubleToUInt64Bits(value)==0x{bits:x}UL&&unchecked((ulong)BitConverter.DoubleToInt64Bits(value))==0x{bits:x}UL&&double.IsNaN(value)?7:1;", $"[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static ulong Bits()=>0x{bits:x}UL;")];
        yield return ["implicit_conversions", Source("return BitConverter.SingleToInt32Bits(1)==0x3f800000&&BitConverter.DoubleToInt64Bits(1f)==0x3ff0000000000000L&&BitConverter.SingleToInt32Bits(BitConverter.Int32BitsToSingle((byte)7))==7?7:1;")];
        yield return ["checked", Source("return checked(BitConverter.SingleToInt32Bits(BitConverter.UInt32BitsToSingle(uint.MaxValue)))==-1&&checked(BitConverter.DoubleToInt64Bits(BitConverter.UInt64BitsToDouble(ulong.MaxValue)))==-1?7:1;")];
        yield return ["named_once", Source("int calls=0;int bits=BitConverter.SingleToInt32Bits(value:Next(ref calls));return calls==1&&bits==0x3f800000?7:1;", "static float Next(ref int calls){calls++;return 1;}")];
        yield return ["alias", Source("return B.DoubleToInt64Bits(B.Int64BitsToDouble(7))==7?7:1;", imports: "using B=System.BitConverter;")];
        yield return ["namespace_alias", Source("return S.BitConverter.SingleToInt32Bits(S.BitConverter.Int32BitsToSingle(7))==7?7:1;", imports: "using S=System;")];
        yield return ["static_import", Source("return SingleToUInt32Bits(UInt32BitsToSingle(7))==7?7:1;", imports: "using static System.BitConverter;")];
        yield return ["global_qualified", Source("return global::System.BitConverter.DoubleToInt64Bits(1)==0x3ff0000000000000L?7:1;", imports: "")];
        yield return ["method_groups", Source("Func<float,uint> encode=BitConverter.SingleToUInt32Bits;Func<uint,float> decode=BitConverter.UInt32BitsToSingle;return encode(decode(0xff800123u))==0xff800123u?7:1;")];
        yield return ["generic_group", Source("return Apply(BitConverter.DoubleToInt64Bits,1d)==0x3ff0000000000000L?7:1;", "static U Apply<T,U>(Func<T,U> f,T value)=>f(value);")];
        yield return ["runtime_view", Source("ReadOnlySpan<double> values=[BitConverter.UInt64BitsToDouble(0x8000000000000000UL),BitConverter.Int64BitsToDouble(1)];return double.IsNegative(values[0])&&values[1]==double.Epsilon?7:1;")];
        yield return ["source_shadow", "namespace System{static class BitConverter{public static int SingleToInt32Bits(float value)=>7;}}static class Program{static int Main()=>System.BitConverter.SingleToInt32Bits(1);}"];
        yield return ["local_shadow", Source("Reader BitConverter=new();return BitConverter.SingleToInt32Bits(1);", imports: "using System;struct Reader{public int SingleToInt32Bits(float value)=>7;}")];
        yield return ["namespace_shadow", "namespace System.BitConverter{static class Value{public static int Read()=>7;}}static class Program{static int Main()=>System.BitConverter.Value.Read();}"];
        yield return ["nameof", Source("return nameof(BitConverter.SingleToUInt32Bits)==\"SingleToUInt32Bits\"?7:1;")];
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void Raw_bits_binding_and_resources_match_csharp(string name, string source)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        compilation.EmitLlvm();
    }

    // JIT constant folding can quiet Single signaling NaNs; Sharpest keeps the supplied bits.
    [Theory]
    [InlineData(0x7f800123u)]
    [InlineData(0xff800123u)]
    public void Signaling_nan_constants_preserve_their_original_bits(uint bits)
    {
        var compilation = FrontendTests.Compile(Source($"float value=BitConverter.UInt32BitsToSingle(0x{bits:x}u);return BitConverter.SingleToUInt32Bits(value)==0x{bits:x}u&&unchecked((uint)BitConverter.SingleToInt32Bits(value))==0x{bits:x}u?7:1;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("BitConverter.SingleToInt32Bits()")]
    [InlineData("BitConverter.SingleToInt32Bits(1d)")]
    [InlineData("BitConverter.SingleToInt32Bits(x:1f)")]
    [InlineData("BitConverter.SingleToInt32Bits<int>(1f)")]
    [InlineData("BitConverter.SingleToInt32Bits(ref value)")]
    [InlineData("BitConverter.Int32BitsToSingle(1L)")]
    [InlineData("BitConverter.UInt32BitsToSingle(-1)")]
    [InlineData("BitConverter.UInt64BitsToDouble(-1L)")]
    [InlineData("BitConverter.DoubleToUInt64Bits(1,2)")]
    [InlineData("BitConverter.GetBytes(1f)")]
    [InlineData("BitConverter.IsLittleEndian")]
    public void Unsupported_calls_remain_diagnostics(string expression) =>
        Assert.False(FrontendTests.Compile(Source($"float value=1;_={expression};return 0;")).Success);

    [Fact]
    public void Calls_are_not_language_constants_and_method_groups_require_exact_types()
    {
        Assert.False(FrontendTests.Compile(Source("const int bits=BitConverter.SingleToInt32Bits(1f);return 0;")).Success);
        Assert.False(FrontendTests.Compile(Source("return 0;", "static int Read(int bits=BitConverter.SingleToInt32Bits(1f))=>bits;")).Success);
        Assert.False(FrontendTests.Compile(Source("Func<int,int> f=BitConverter.SingleToInt32Bits;return 0;")).Success);
        Assert.False(FrontendTests.Compile(Source("Func<float,int> f=BitConverter.SingleToUInt32Bits;return 0;")).Success);
    }

    [Fact]
    public void Runtime_source_paths_and_method_names_do_not_grant_intrinsic_bodies()
    {
        const string path = "<sharpest-runtime>/BitConverter.sp";
        var normal = Compilation.Create(new SourceFile(path, "namespace System{static class BitConverter{public static int SingleToInt32Bits(float value)=>7;}}static class Program{static int Main()=>System.BitConverter.SingleToInt32Bits(1);}"));
        Assert.True(normal.Success, string.Join("\n", normal.Diagnostics));
        Assert.Equal(7, normal.Interpret());
        var fakeExtern = Compilation.Create(new SourceFile(path, "using System;static class Program{static extern int SingleToInt32Bits(float value);static int Main()=>BitConverter.SingleToInt32Bits(1);}"));
        Assert.False(fakeExtern.Success);
        Assert.Throws<InvalidOperationException>(() => fakeExtern.EmitLlvm());
    }

    private static Compilation Library() => Compilation.CreateLibrary(new SourceFile("bits.sp", """
        using System;
        static class Api {
            public static int EncodeI32(float x) => BitConverter.SingleToInt32Bits(x);
            public static uint EncodeU32(float x) => BitConverter.SingleToUInt32Bits(x);
            public static float DecodeI32(int x) => BitConverter.Int32BitsToSingle(x);
            public static float DecodeU32(uint x) => BitConverter.UInt32BitsToSingle(x);
            public static long EncodeI64(double x) => BitConverter.DoubleToInt64Bits(x);
            public static ulong EncodeU64(double x) => BitConverter.DoubleToUInt64Bits(x);
            public static double DecodeI64(long x) => BitConverter.Int64BitsToDouble(x);
            public static double DecodeU64(ulong x) => BitConverter.UInt64BitsToDouble(x);
        }
        """));

    private static readonly NativeExport[] Exports = [new("ei32", "Api.EncodeI32"), new("eu32", "Api.EncodeU32"), new("di32", "Api.DecodeI32"), new("du32", "Api.DecodeU32"), new("ei64", "Api.EncodeI64"), new("eu64", "Api.EncodeU64"), new("di64", "Api.DecodeI64"), new("du64", "Api.DecodeU64")];

    [Fact]
    public void Facade_uses_eight_bitcasts_without_numeric_conversions_or_static_view_encoding()
    {
        var library = Library();
        Assert.True(library.Success, string.Join("\n", library.Diagnostics));
        var methods = library.Hir!.Functions.Where(f => f.Symbol.Container == "System.BitConverter").ToArray();
        Assert.Equal(8, methods.Length);
        foreach (var method in methods)
        {
            var statement = Assert.IsType<HirReturn>(Assert.Single(method.Body.Statements));
            var cast = Assert.IsType<HirUnary>(statement.Value);
            Assert.Equal(UnaryOperator.BitCast, cast.Operator);
            Assert.Equal(TargetLayout.Get(cast.Type).Size, TargetLayout.Get(cast.Operand.Type).Size);
        }
        var ir = library.EmitLibraryLlvm(Exports);
        foreach (var fragment in new[] { "bitcast float", "bitcast double", "bitcast i32", "bitcast i64" }) Assert.Contains(fragment, ir);
        foreach (var forbidden in new[] { "sitofp", "uitofp", "fptosi", "fptoui", "fpext", "fptrunc", "@HeapAlloc" }) Assert.DoesNotContain(forbidden, ir);
        var noUse = FrontendTests.Compile("static class Program{static int Main()=>0;}");
        Assert.DoesNotContain(noUse.Hir!.Functions, f => f.Symbol.Container == "System.BitConverter");
        var view = FrontendTests.Compile(Source("ReadOnlySpan<float> values=[BitConverter.Int32BitsToSingle(1)];return values[0]==float.Epsilon?7:1;"));
        Assert.True(view.Success, string.Join("\n", view.Diagnostics));
        Assert.DoesNotContain(view.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions), i => i is LirStaticView);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_casts_preserve_dynamic_input_bits_in_each_direction(bool optimize)
    {
        var library = Library();
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(library, Path.Combine(directory.Path, "bits.dll"), Exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        try
        {
            T Load<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
            var ei32 = Load<EncodeI32>("ei32"); var eu32 = Load<EncodeU32>("eu32");
            var di32 = Load<DecodeI32>("di32"); var du32 = Load<DecodeU32>("du32");
            var ei64 = Load<EncodeI64>("ei64"); var eu64 = Load<EncodeU64>("eu64");
            var di64 = Load<DecodeI64>("di64"); var du64 = Load<DecodeU64>("du64");
            var singles = new List<uint> { 0, 0x80000000, 1, 0x80000001, 0x007fffff, 0x807fffff, 0x00800000, 0x80800000, 0x3f7fffff, 0x3f800000, 0x3f800001, 0xbf800000, 0x7f7fffff, 0xff7fffff, 0x7f800000, 0xff800000, 0x7fc12345, 0xffc12345, 0x7f800001, 0xff800001 };
            var doubles = new List<ulong> { 0, 0x8000000000000000, 1, 0x8000000000000001, 0x000fffffffffffff, 0x800fffffffffffff, 0x0010000000000000, 0x8010000000000000, 0x3fefffffffffffff, 0x3ff0000000000000, 0x3ff0000000000001, 0xbff0000000000000, 0x7fefffffffffffff, 0xffefffffffffffff, 0x7ff0000000000000, 0xfff0000000000000, 0x7ff8123456789abc, 0xfff8123456789abc, 0x7ff0000000000001, 0xfff0000000000001 };
            var random = new Random(475);
            var bytes = new byte[8];
            for (int i = 0; i < 8; i++)
            {
                random.NextBytes(bytes);
                singles.Add(BitConverter.ToUInt32(bytes, 0));
                doubles.Add(BitConverter.ToUInt64(bytes, 0));
            }
            foreach (var bits in singles)
            {
                var value = BitConverter.UInt32BitsToSingle(bits);
                Assert.Equal(unchecked((int)bits), ei32(value));
                Assert.Equal(bits, eu32(value));
                Assert.Equal(bits, BitConverter.SingleToUInt32Bits(di32(unchecked((int)bits))));
                Assert.Equal(bits, BitConverter.SingleToUInt32Bits(du32(bits)));
            }
            foreach (var bits in doubles)
            {
                var value = BitConverter.UInt64BitsToDouble(bits);
                Assert.Equal(unchecked((long)bits), ei64(value));
                Assert.Equal(bits, eu64(value));
                Assert.Equal(bits, BitConverter.DoubleToUInt64Bits(di64(unchecked((long)bits))));
                Assert.Equal(bits, BitConverter.DoubleToUInt64Bits(du64(bits)));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int EncodeI32(float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint EncodeU32(float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float DecodeI32(int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float DecodeU32(uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long EncodeI64(double value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong EncodeU64(double value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double DecodeI64(long value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double DecodeU64(ulong value);
}
