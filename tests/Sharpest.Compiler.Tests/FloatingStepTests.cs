using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FloatingStepTests
{
    private static string Source(string body, string members = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Shared()
    {
        foreach (var (type, math, one) in new[] { ("float", "MathF", "1f"), ("double", "Math", "1d") })
        {
            yield return [type + "_zeros", Source($"return {math}.BitIncrement(0)=={type}.Epsilon&&{math}.BitIncrement(-0.0)=={type}.Epsilon&&{math}.BitDecrement(0)==-{type}.Epsilon&&{type}.BitDecrement(-0.0)==-{type}.Epsilon?7:1;".Replace("-0.0", type == "float" ? "-0.0f" : "-0.0d"))];
            yield return [type + "_subnormal_zero_sign", Source($"{type} a={type}.BitIncrement(-{type}.Epsilon),b={type}.BitDecrement({type}.Epsilon);return a==0&&{type}.IsNegative(a)&&b==0&&!{type}.IsNegative(b)?7:1;")];
            yield return [type + "_limits", Source($"return {math}.BitIncrement({type}.PositiveInfinity)=={type}.PositiveInfinity&&{math}.BitDecrement({type}.NegativeInfinity)=={type}.NegativeInfinity&&{math}.BitIncrement({type}.NegativeInfinity)=={type}.MinValue&&{math}.BitDecrement({type}.PositiveInfinity)=={type}.MaxValue?7:1;")];
            yield return [type + "_overflow", Source($"return {type}.IsPositiveInfinity(checked({math}.BitIncrement({type}.MaxValue)))&&{type}.IsNegativeInfinity(checked({math}.BitDecrement({type}.MinValue)))?7:1;")];
            yield return [type + "_neighbor", Source($"{type} a={type}.BitIncrement({one}),b={type}.BitDecrement({one});return a>{one}&&b<{one}&&{type}.BitDecrement(a)=={one}&&{type}.BitIncrement(b)=={one}?7:1;")];
            yield return [type + "_nan", Source($"return {type}.IsNaN({math}.BitIncrement({type}.NaN))&&{type}.IsNaN({type}.BitDecrement(-{type}.NaN))?7:1;")];
        }
        yield return ["groups_aliases_generic", Source("Func<double,double> next=Step,prev=Math.BitDecrement;Func<float,float> nextF=MathF.BitIncrement;return Apply(next,1d)>1&&Apply<double>(Math.BitIncrement,1)>1&&prev(1)<1&&nextF(0)==F.Epsilon&&D.BitIncrement(x:0)==D.Epsilon?7:1;", "static double Step(double x)=>Math.BitIncrement(x);static T Apply<T>(Func<T,T> f,T x)=>f(x);", "using System;using F=float;using D=double;")];
        yield return ["static_import", Source("return BitIncrement(x:0)==double.Epsilon&&BitDecrement(x:0)==-double.Epsilon?7:1;", imports: "using static System.Math;")];
        yield return ["exact_types", Source("return Tag(Math.BitIncrement(1f))==2&&Tag(MathF.BitIncrement(1))==1&&Tag(float.BitDecrement(1))==1?7:1;", "static int Tag(float x)=>1;static int Tag(double x)=>2;")];
        yield return ["single_evaluation", Source("int calls=0;double x=double.BitIncrement(Next(ref calls));return calls==1&&x>1?7:1;", "static double Next(ref int n){n++;return 1;}")];
        yield return ["runtime_view", Source("ReadOnlySpan<double> a=[double.BitIncrement(0),double.BitDecrement(0)];return a[0]==double.Epsilon&&a[1]==-double.Epsilon?7:1;")];
        yield return ["source_shadow", "namespace System{static class Math{public static double BitIncrement(double x)=>7;}}static class Program{static int Main()=>(int)System.Math.BitIncrement(1);}"];
        yield return ["local_shadow", Source("Local Math=new();return (int)Math.BitIncrement(1);", imports: "using System;struct Local{public double BitIncrement(double x)=>7;}")];
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void Adjacent_values_types_binding_and_resources_match_csharp(string name, string source)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
    }

    [Theory]
    [InlineData("double.BitIncrement()")]
    [InlineData("float.BitDecrement(1f,2f)")]
    [InlineData("double.BitIncrement(d:1)")]
    [InlineData("double.BitIncrement<int>(1)")]
    [InlineData("double.BitDecrement(ref x)")]
    [InlineData("MathF.BitIncrement(1d)")]
    [InlineData("Math.BitDecrement<float>(1d)")]
    [InlineData("Math.BitIncrement(out x)")]
    public void Unsupported_calls_remain_diagnostics(string expression)
    {
        Assert.False(FrontendTests.Compile(Source($"double x=1;return (int)({expression});")).Success);
    }

    [Fact]
    public void Step_calls_are_not_language_constants_or_optional_defaults()
    {
        Assert.False(FrontendTests.Compile(Source("const double x=double.BitIncrement(0);return 7;")).Success);
        Assert.False(FrontendTests.Compile(Source("return 7;", "static double Get(double x=double.BitIncrement(0))=>x;")).Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Interpreter_step_preserves_nan_sign_payload_and_signaling_bit(bool single)
    {
        var type = single ? TypeSymbol.Float : TypeSymbol.Double;
        ulong[] inputs = single
            ? [0x7fc12345, 0xffc12345, 0x7f800001, 0xff800001]
            : [0x7ff8123456789abc, 0xfff8123456789abc, 0x7ff0000000000001, 0xfff0000000000001];
        foreach (var bits in inputs)
        {
            var raw = unchecked((long)bits);
            Assert.Equal(raw, FloatingMath.Evaluate(UnaryOperator.FloatBitIncrement, raw, type));
            Assert.Equal(raw, FloatingMath.Evaluate(UnaryOperator.FloatBitDecrement, raw, type));
        }
    }

    private static Compilation Library() => Compilation.CreateLibrary(new SourceFile("steps.sp", """
        static class Api {
            public static float Up32(float x) => float.BitIncrement(x);
            public static float Down32(float x) => float.BitDecrement(x);
            public static double Up64(double x) => double.BitIncrement(x);
            public static double Down64(double x) => double.BitDecrement(x);
        }
        """));
    private static readonly NativeExport[] Exports = [new("up32", "Api.Up32"), new("down32", "Api.Down32"), new("up64", "Api.Up64"), new("down64", "Api.Down64")];

    [Fact]
    public void Helpers_are_integer_only_and_unsupported_static_encoding_falls_back_to_runtime()
    {
        var library = Library();
        Assert.True(library.Success, string.Join("\n", library.Diagnostics));
        var ir = library.EmitLibraryLlvm(Exports);
        Assert.Equal(1, ir.Split("define internal float @sharpest_step_float", StringSplitOptions.None).Length - 1);
        Assert.Equal(1, ir.Split("define internal double @sharpest_step_double", StringSplitOptions.None).Length - 1);
        Assert.Contains("add i32 %bits, %delta", ir);
        Assert.Contains("add i64 %bits, %delta", ir);
        foreach (var forbidden in new[] { "fadd", "fsub", "fcmp", "nsw", "nuw", "@HeapAlloc" }) Assert.DoesNotContain(forbidden, ir);
        var view = FrontendTests.Compile(Source("ReadOnlySpan<double> a=[double.BitIncrement(0),double.BitDecrement(0)];return a[0]==double.Epsilon&&a[1]==-double.Epsilon?7:1;"));
        Assert.True(view.Success, string.Join("\n", view.Diagnostics));
        Assert.DoesNotContain(view.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions), i => i is LirStaticView);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_steps_match_host_bits_at_boundaries_and_small_seeded_inputs(bool optimize)
    {
        var library = Library();
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(library, Path.Combine(directory.Path, "steps.dll"), Exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        try
        {
            var up32 = Marshal.GetDelegateForFunctionPointer<Step32>(NativeLibrary.GetExport(module, "up32"));
            var down32 = Marshal.GetDelegateForFunctionPointer<Step32>(NativeLibrary.GetExport(module, "down32"));
            var up64 = Marshal.GetDelegateForFunctionPointer<Step64>(NativeLibrary.GetExport(module, "up64"));
            var down64 = Marshal.GetDelegateForFunctionPointer<Step64>(NativeLibrary.GetExport(module, "down64"));
            var bits32 = new List<uint> { 0, 0x80000000, 1, 0x80000001, 0x007fffff, 0x807fffff, 0x00800000, 0x80800000, 0x3f7fffff, 0x3f800000, 0x3f800001, 0xbf800000, 0x7f7fffff, 0xff7fffff, 0x7f800000, 0xff800000, 0x7fc12345, 0xffc12345, 0x7f800001, 0xff800001 };
            var bits64 = new List<ulong> { 0, 0x8000000000000000, 1, 0x8000000000000001, 0x000fffffffffffff, 0x800fffffffffffff, 0x0010000000000000, 0x8010000000000000, 0x3fefffffffffffff, 0x3ff0000000000000, 0x3ff0000000000001, 0xbff0000000000000, 0x7fefffffffffffff, 0xffefffffffffffff, 0x7ff0000000000000, 0xfff0000000000000, 0x7ff8123456789abc, 0xfff8123456789abc, 0x7ff0000000000001, 0xfff0000000000001 };
            var random = new Random(473);
            var bytes = new byte[8];
            for (int i = 0; i < 16; i++)
            {
                random.NextBytes(bytes);
                bits32.Add(BitConverter.ToUInt32(bytes, 0));
                bits64.Add(BitConverter.ToUInt64(bytes, 0));
            }
            foreach (uint bits in bits32)
            {
                float x = BitConverter.Int32BitsToSingle(unchecked((int)bits));
                Assert.Equal(BitConverter.SingleToInt32Bits(MathF.BitIncrement(x)), BitConverter.SingleToInt32Bits(up32(x)));
                Assert.Equal(BitConverter.SingleToInt32Bits(MathF.BitDecrement(x)), BitConverter.SingleToInt32Bits(down32(x)));
            }
            foreach (ulong bits in bits64)
            {
                double x = BitConverter.Int64BitsToDouble(unchecked((long)bits));
                Assert.Equal(BitConverter.DoubleToInt64Bits(Math.BitIncrement(x)), BitConverter.DoubleToInt64Bits(up64(x)));
                Assert.Equal(BitConverter.DoubleToInt64Bits(Math.BitDecrement(x)), BitConverter.DoubleToInt64Bits(down64(x)));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float Step32(float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate double Step64(double value);
}
