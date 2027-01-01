using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MathClampTests
{
    private static readonly string[] Types = ["byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "nint", "nuint", "float", "double"];
    private static string Source(string body, string members = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static string Tags => string.Concat(Types.Select((type, index) => $"static int Tag({type} value)=>{index};"));

    public static IEnumerable<object[]> Values()
    {
        for (int index = 0; index < Types.Length; index++)
        {
            var type = Types[index];
            yield return [type, Source($"{type} x=7,min=3,max=9;return Tag(Math.Clamp(x,min,max))=={index}&&Math.Clamp(x,min,max)==7&&Math.Clamp(min,x,max)==7&&Math.Clamp(max,min,x)==7&&{type}.Clamp(x,min,max)==7&&{type}.Clamp(x,min,min)==min?7:1;", Tags)];
        }
        yield return ["wide_unsigned", Source("uint a=uint.MaxValue;ulong b=ulong.MaxValue;nuint c=nuint.MaxValue;return Math.Clamp(a,2147483648u,a)==a&&Math.Clamp(b,9223372036854775808UL,b)==b&&Math.Clamp(c,(nuint)0,c)==c?7:1;")];
        yield return ["wide_signed", Source("long a=long.MinValue;nint b=nint.MinValue;return Math.Clamp(a,a,-1L)==a&&Math.Clamp(b,b,(nint)(-1))==b&&Math.Clamp(long.MaxValue,a,0L)==0?7:1;")];
        yield return ["char_promotion", Source("char x='m',min='a',max='z';return Tag(Math.Clamp(x,min,max))==3&&Math.Clamp(x,min,max)==x?7:1;", Tags)];
        foreach (var type in new[] { "float", "double" })
        {
            yield return [type + "_nan_bounds", Source($"return {type}.IsNaN(Math.Clamp({type}.NaN,1,2))&&Math.Clamp(({type})5,{type}.NaN,3)==3&&Math.Clamp(({type})1,2,{type}.NaN)==2&&Math.Clamp(({type})5,{type}.NaN,{type}.NaN)==5?7:1;")];
            yield return [type + "_zero", Source($"{type} n=-0.0{(type == "float" ? "f" : "d")},p=0;return {type}.IsNegative(Math.Clamp(n,p,p))&&!{type}.IsNegative(Math.Clamp(p,n,n))?7:1;")];
            yield return [type + "_infinity", Source($"return Math.Clamp({type}.NegativeInfinity,-1,1)==-1&&Math.Clamp({type}.PositiveInfinity,-1,1)==1&&Math.Clamp({type}.Epsilon,({type})0,{type}.PositiveInfinity)=={type}.Epsilon?7:1;")];
        }
        yield return ["named_order", Source("int trace=0;int x=Math.Clamp(max:Next(ref trace,9),value:Next(ref trace,7),min:Next(ref trace,3));return x==7&&trace==973?7:1;", "static int Next(ref int trace,int n){trace=trace*10+n;return n;}")];
        yield return ["primitive_named_order", Source("int trace=0;int x=int.Clamp(max:Next(ref trace,9),value:Next(ref trace,7),min:Next(ref trace,3));return x==7&&trace==973?7:1;", "static int Next(ref int trace,int n){trace=trace*10+n;return n;}")];
        yield return ["snapshot", Source("int x=3;int value=int.Clamp(x++,x++,x++);return value==4&&x==6?7:1;")];
        yield return ["type_alias", Source("return M.Clamp(7,3,9);", imports: "using M=System.Math;")];
        yield return ["primitive_alias", Source("return N.Clamp(7,3,9);", imports: "using N=int;")];
        yield return ["native_framework", Source("return (int)System.IntPtr.Clamp(7,3,9);")];
        yield return ["static_import", Source("return Clamp(7,3,9);", imports: "using static System.Math;")];
        yield return ["method_group", Source("Func<float,float,float,float> f=Math.Clamp;Func<nint,nint,nint,nint> n=Math.Clamp;return f(7,3,9)==7&&n(7,3,9)==7?7:1;")];
        yield return ["generic_method_group", Source("return Apply<float>(Math.Clamp,7,3,9)==7?7:1;", "static T Apply<T>(Func<T,T,T,T> f,T x,T min,T max)=>f(x,min,max);")];
        yield return ["local_value", "using System;struct Reader{public int Clamp(int x,int a,int b)=>7;}static class Program{static int Main(){Reader Math=default;return Math.Clamp(0,0,0);}}"];
        yield return ["source_type", "namespace System{static class Math{public static int Clamp(int x,int a,int b)=>7;}}static class Program{static int Main()=>System.Math.Clamp(0,0,0);}"];
        yield return ["runtime_view", Source("ReadOnlySpan<int> data=[int.Clamp(7,3,9)];return data[0];")];
        yield return ["unreached_invalid", Source("if(Read()){ReadOnlySpan<int> data=[int.Clamp(0,9,3)];return data[0];}return 7;", "static bool Read()=>false;")];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Clamp_values_types_order_and_binding_match_csharp(string name, string source)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("return int.Clamp(1,2);")]
    [InlineData("return int.Clamp(1,2,3,4);")]
    [InlineData("return int.Clamp<int>(1,2,3);")]
    [InlineData("return int.Clamp(value:1,min:0,min:2);")]
    [InlineData("return int.Clamp(x:1,min:0,max:2);")]
    [InlineData("return int.Clamp(min:0,1,max:2);")]
    [InlineData("int x=1;return int.Clamp(ref x,0,2);")]
    [InlineData("return int.Clamp(1.0,0,2);")]
    [InlineData("return (int)float.Clamp(1.0,0,2);")]
    [InlineData("return char.Clamp('a','a','z');")]
    [InlineData("const int x=int.Clamp(1,0,2);return x;")]
    [InlineData("const int x=Math.Clamp(1,0,2);return x;")]
    [InlineData("return (int)MathF.Clamp(1f,0f,2f);")]
    public void Invalid_or_unsupported_clamp_forms_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source(body)).Success);

    [Fact]
    public void Clamp_is_not_a_constant_parameter_default() =>
        Assert.False(FrontendTests.Compile(Source("return 0;", "static int Read(int x=int.Clamp(1,0,2))=>x;")).Success);

    public static IEnumerable<object[]> InvalidRanges() => Types.Select(type => new object[] { type, Source($"unchecked{{_ = Math.Clamp(({type})7,({type})9,({type})3);}}return 0;") });

    [Theory]
    [MemberData(nameof(InvalidRanges))]
    public void Invalid_range_panics_even_when_the_result_is_discarded(string type, string source)
    {
        _ = type;
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentException>(error.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Native_ir_uses_signed_unsigned_and_ordered_floating_comparisons()
    {
        var compilation = FrontendTests.Compile(Source("return Work(7,3,9)==7?7:1;", "static long Work(long x,long min,long max)=>long.Clamp(x,min,max);static ulong Unsigned(ulong x,ulong min,ulong max)=>ulong.Clamp(x,min,max);static double Floating(double x,double min,double max)=>double.Clamp(x,min,max);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Contains("icmp sgt i64", ir);
        Assert.Contains("icmp ugt i64", ir);
        Assert.Contains("fcmp ogt double", ir);
        Assert.DoesNotContain("fcmp fast", ir);
        Assert.DoesNotContain("@sharpest_alloc", ir);
    }

    private static string NativeSource() => Source("int trace=0;int x=int.Clamp(max:Next(ref trace,9),value:Next(ref trace,7),min:Next(ref trace,3));nuint u=nuint.MaxValue;double n=-0.0;ReadOnlySpan<int> data=[int.Clamp(7,3,9)];return x==7&&trace==973&&Math.Clamp(u,(nuint)0,u)==u&&Math.Clamp(long.MinValue,long.MinValue,0L)==long.MinValue&&double.IsNegative(double.Clamp(n,0,0))&&double.IsNaN(Math.Clamp(double.NaN,1,2))&&Math.Clamp(5f,float.NaN,3f)==3&&data[0]==7?7:1;", "static int Next(ref int trace,int n){trace=trace*10+n;return n;}");

    [WindowsTheory]
    [InlineData("values", 7)]
    [InlineData("integer", 70)]
    [InlineData("unsigned", 70)]
    [InlineData("nan_value", 70)]
    public async Task Native_clamp_preserves_values_or_panics_after_argument_evaluation(string mode, int expected)
    {
        var source = mode switch
        {
            "values" => NativeSource(),
            "integer" => Source("_ = Math.Clamp(7,9,3);return 0;"),
            "unsigned" => Source("_ = nuint.Clamp((nuint)7,(nuint)9,(nuint)3);return 0;"),
            _ => Source("_ = Math.Clamp(double.NaN,2.0,1.0);return 0;")
        };
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (expected == 7) Assert.Equal(7, compilation.Interpret());
        else Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, mode + ".exe"), optimize: true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
