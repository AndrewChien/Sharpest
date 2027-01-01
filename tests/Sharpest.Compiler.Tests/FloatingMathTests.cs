using System.Globalization;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FloatingMathTests
{
    private static string Source(string body, string members = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Shared()
    {
        yield return ["double_basic", Source("return Math.Abs(-3.5)==3.5&&Math.Sign(-3.5)==-1&&Math.Min(-3.5,2)==-3.5&&Math.Max(-3.5,2)==2&&Math.Sqrt(9)==3?7:1;")];
        yield return ["float_basic", Source("return MathF.Abs(-3.5f)==3.5f&&MathF.Sign(-3.5f)==-1&&MathF.Min(-3.5f,2)==-3.5f&&MathF.Max(-3.5f,2)==2&&MathF.Sqrt(9)==3?7:1;")];
        yield return ["math_float_overloads", Source("float x=-3.5f;return Tag(Math.Abs(x))==1&&Math.Sign(x)==-1&&Tag(Math.Min(x,2))==1&&Tag(Math.Max(x,2))==1&&Tag(Math.Sqrt(x))==2?7:1;", "static int Tag(float x)=>1;static int Tag(double x)=>2;")];
        foreach (var (type, math, suffix) in new[] { ("float", "MathF", "f"), ("double", "Math", "d") })
        {
            yield return [type + "_rounding", Source($"return {math}.Floor(2.75{suffix})==2&&{math}.Floor(-2.75{suffix})==-3&&{math}.Ceiling(2.75{suffix})==3&&{math}.Ceiling(-2.75{suffix})==-2&&{math}.Truncate(2.75{suffix})==2&&{math}.Truncate(-2.75{suffix})==-2?7:1;")];
            yield return [type + "_ties", Source($"return {math}.Round(0.5{suffix})==0&&{math}.Round(-0.5{suffix})==0&&{math}.Round(1.5{suffix})==2&&{math}.Round(2.5{suffix})==2&&{math}.Round(-1.5{suffix})==-2&&{math}.Round(-2.5{suffix})==-2?7:1;")];
            yield return [type + "_zeros", Source($"{type} n=-0.0{suffix},p=0;return {type}.IsNegative(n)&&!{type}.IsNegative(p)&&!{type}.IsNegative({math}.Abs(n))&&{type}.IsNegative({math}.Sqrt(n))&&{type}.IsNegative({math}.Round(-0.5{suffix}))&&{type}.IsNegative({math}.Ceiling(-{type}.Epsilon))&&{math}.Sign(n)==0?7:1;")];
            yield return [type + "_minmax_zero", Source($"{type} n=-0.0{suffix},p=0;return {type}.IsNegative({math}.Min(n,p))&&{type}.IsNegative({math}.Min(p,n))&&!{type}.IsNegative({math}.Max(n,p))&&!{type}.IsNegative({math}.Max(p,n))?7:1;")];
            yield return [type + "_minmax_nan", Source($"{type} n={type}.NaN;return {type}.IsNaN({math}.Min(n,1))&&{type}.IsNaN({math}.Min(1,n))&&{type}.IsNaN({math}.Max(n,1))&&{type}.IsNaN({math}.Max(1,n))?7:1;")];
            yield return [type + "_infinity", Source($"return {math}.Sign({type}.NegativeInfinity)==-1&&{math}.Sign({type}.PositiveInfinity)==1&&{type}.IsPositiveInfinity({math}.Sqrt({type}.PositiveInfinity))&&{type}.IsNaN({math}.Sqrt(-1))&&{type}.IsNaN({math}.Floor({type}.NaN))&&{type}.IsNegativeInfinity({math}.Ceiling({type}.NegativeInfinity))?7:1;")];
            yield return [type + "_primitive", Source($"return {type}.Abs(value:-3)==3&&{type}.Sign(value:-3)==-1&&{type}.Sqrt(x:9)==3&&{type}.Floor(x:2.5{suffix})==2&&{type}.Ceiling(x:2.5{suffix})==3&&{type}.Truncate(x:-2.5{suffix})==-2&&{type}.Round(x:2.5{suffix})==2&&{type}.IsNegative({(type == "float" ? "f" : "d")}:-0.0{suffix})?7:1;")];
        }
        yield return ["named_math", Source("return Math.Abs(value:-3.5)==3.5&&Math.Sign(value:-3.5)==-1&&Math.Sqrt(d:9)==3&&Math.Floor(d:2.5)==2&&Math.Ceiling(a:2.5)==3&&Math.Truncate(d:2.5)==2&&Math.Round(a:2.5)==2?7:1;")];
        yield return ["named_mathf", Source("return MathF.Abs(x:-3.5f)==3.5f&&MathF.Sign(x:-3.5f)==-1&&MathF.Sqrt(x:9)==3&&MathF.Floor(x:2.5f)==2&&MathF.Ceiling(x:2.5f)==3&&MathF.Truncate(x:2.5f)==2&&MathF.Round(x:2.5f)==2?7:1;")];
        yield return ["named_order", Source("int trace=0;float x=MathF.Min(y:Next(ref trace,2),x:Next(ref trace,1));double y=Math.Max(val2:Next(ref trace,3),val1:Next(ref trace,4));return trace==2134&&x==1&&y==4?7:1;", "static float Next(ref int trace,int n){trace=trace*10+n;return n;}")];
        yield return ["single_evaluation", Source("float x=-3;double y=-4;var a=MathF.Abs(x++);var b=Math.Abs(y++);return a==3&&b==4&&x==-2&&y==-3?7:1;")];
        yield return ["aliases", Source("return F.Sqrt(9)+M.Round(2.5)==5?7:1;", imports: "using F=System.MathF;using M=System.Math;")];
        yield return ["namespace_alias", Source("return S.MathF.Round(2.5f)+S.Math.Sqrt(9)==5?7:1;", imports: "using S=System;")];
        yield return ["static_import", Source("return Round(2.5f)+Sqrt(9)==5?7:1;", imports: "using static System.MathF;")];
        yield return ["qualified", Source("return global::System.MathF.Sqrt(9)==3?7:1;", imports: "")];
        yield return ["method_groups", Source("Func<float,float> f=MathF.Round;Func<double,double> d=Math.Sqrt;Func<float,float,float> m=Math.Min;return f(2.5f)==2&&d(9)==3&&m(1,2)==1?7:1;")];
        yield return ["generic_method_group", Source("return Apply<float>(MathF.Round,2.5f)==2&&Apply<double>(Math.Round,3.5)==4?7:1;", "static T Apply<T>(Func<T,T> f,T value)=>f(value);")];
        yield return ["primitive_alias", Source("return F.Round(x:2.5f)==2&&D.Sqrt(x:9)==3?7:1;", imports: "using F=float;using D=double;")];
        yield return ["source_type", "using System;class MathF{public static int Round(int x)=>x+5;}static class Program{static int Main()=>MathF.Round(2);}"];
        yield return ["source_system_type", "namespace System{static class MathF{public static int Sqrt(int x)=>x+4;}}static class Program{static int Main()=>System.MathF.Sqrt(3);}"];
        yield return ["source_namespace", "namespace System.MathF{static class Values{public static int Read()=>7;}}static class Program{static int Main()=>System.MathF.Values.Read();}"];
        yield return ["local_value", "using System;struct Reader{public int Abs(int x)=>x+4;}static class Program{static int Main(){Reader MathF=default;return MathF.Abs(3);}}"];
        yield return ["independent_math_shadow", "using System;class Math{public static int Read()=>4;}static class Program{static int Main()=>Math.Read()+(int)MathF.Sqrt(9);}"];
        yield return ["independent_mathf_shadow", "using System;class MathF{public static int Read()=>4;}static class Program{static int Main()=>MathF.Read()+(int)Math.Sqrt(9);}"];
        yield return ["nameof", Source("return nameof(MathF)==\"MathF\"&&nameof(MathF.Round)==\"Round\"?7:1;")];
        yield return ["runtime_views", Source("ReadOnlySpan<double> a=[double.Sqrt(4),double.Round(2.5),double.Abs(-3)];ReadOnlySpan<int> b=[double.Sign(-3)];ReadOnlySpan<bool> c=[double.IsNegative(-0.0)];return a[0]==2&&a[1]==2&&a[2]==3&&b[0]==-1&&c[0]?7:1;")];
        yield return ["unreached_nan_view", Source("if(Read()){ReadOnlySpan<int> a=[double.Sign(double.NaN)];return a[0];}return 7;", "static bool Read()=>false;")];
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void Floating_math_values_binding_and_resources_match_csharp(string name, string source)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("const double x=Math.Sqrt(4);return 0;")]
    [InlineData("const float x=float.Round(2.5f);return 0;")]
    [InlineData("return (int)Math.Round(2.5,1);")]
    [InlineData("return (int)MathF.Clamp(1,0,2);")]
    [InlineData("return (int)MathF.Sin(1);")]
    [InlineData("return (int)MathF.Sqrt(4.0);")]
    [InlineData("return (int)MathF.Round(value:2.5f);")]
    [InlineData("return (int)Math.Round(d:2.5);")]
    [InlineData("return (int)double.Abs(x:-1);")]
    [InlineData("return (int)double.Sqrt(value:4);")]
    [InlineData("double x=4;return (int)double.Sqrt(ref x);")]
    [InlineData("return (int)float.Sqrt<int>(4);")]
    [InlineData("return float.IsNegative<int>(-1)?7:1;")]
    [InlineData("return float.IsNegative(value:-1)?7:1;")]
    [InlineData("return (int)double.Round();")]
    public void Unsupported_overloads_and_invalid_calls_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source(body)).Success);

    [Theory]
    [InlineData("double value=double.Sqrt(4)")]
    [InlineData("float value=MathF.Round(2.5f)")]
    public void Math_calls_cannot_supply_constant_parameter_defaults(string parameter) =>
        Assert.False(FrontendTests.Compile(Source("return 0;", "static void Read(" + parameter + "){}" )).Success);

    [Theory]
    [InlineData("Math.Sign(double.NaN)")]
    [InlineData("MathF.Sign(float.NaN)")]
    [InlineData("double.Sign(double.NaN)")]
    [InlineData("float.Sign(float.NaN)")]
    public void Sign_of_nan_panics(string expression)
    {
        var compilation = FrontendTests.Compile(Source("return " + expression + ";"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.Contains("fcmp uno", compilation.EmitLlvm());
    }

    [Fact]
    public void Mathf_facade_is_independent_and_loaded_on_demand()
    {
        var primitive = FrontendTests.Compile(Source("return (int)float.Sqrt(49);"));
        Assert.True(primitive.Success, string.Join("\n", primitive.Diagnostics));
        Assert.DoesNotContain(primitive.Hir!.Functions, f => f.Symbol.Container is "System.Math" or "System.MathF");
        var mathf = FrontendTests.Compile(Source("return (int)MathF.Sqrt(49);"));
        Assert.True(mathf.Success, string.Join("\n", mathf.Diagnostics));
        Assert.Equal(11, mathf.Hir!.Functions.Count(f => f.Symbol.Container == "System.MathF"));
        Assert.DoesNotContain(mathf.Hir.Functions, f => f.Symbol.Container == "System.Math");
    }

    [Fact]
    public void Math_ir_has_only_used_intrinsics_and_no_crt_rounding_or_fast_math()
    {
        var plain = FrontendTests.Compile(Source("return 7;"));
        Assert.True(plain.Success, string.Join("\n", plain.Diagnostics));
        Assert.DoesNotContain("@llvm.sqrt", plain.EmitLlvm());
        Assert.DoesNotContain("@sharpest_round_", plain.EmitLlvm());
        var compilation = FrontendTests.Compile(Source("return Work(-2.5f,3.5)==2?7:1;",
            "static double Work(float x,double y)=>float.Round(x)+double.Sqrt(y)+double.Abs(y)+double.Floor(y)+double.Ceiling(y)+double.Truncate(y);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Contains("@llvm.sqrt.f64", ir);
        Assert.Contains("@llvm.fabs.f64", ir);
        Assert.DoesNotContain("@llvm.sqrt.f32", ir);
        Assert.DoesNotContain("@llvm.fabs.f32", ir);
        Assert.Contains("@sharpest_round_float", ir);
        Assert.Contains("@sharpest_round_double", ir);
        Assert.DoesNotContain("@llvm.floor", ir);
        Assert.DoesNotContain("@llvm.ceil", ir);
        Assert.DoesNotContain("@llvm.roundeven", ir);
        Assert.DoesNotContain("@floor(", ir);
        Assert.DoesNotContain("@ceil(", ir);
        Assert.DoesNotContain("fcmp fast", ir);
        Assert.DoesNotContain("fadd fast", ir);
    }

    private static string BoundarySource(bool single)
    {
        var type = single ? "float" : "double";
        var math = single ? "MathF" : "Math";
        var values = new List<double> { 0, -0.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            0.25, -0.25, 0.5, -0.5, 0.75, -0.75, 1, -1, 1.5, -1.5, 2.5, -2.5, 3.5, -3.5,
            single ? float.Epsilon : double.Epsilon, single ? -float.Epsilon : -double.Epsilon,
            single ? 8388607.5 : 4503599627370495.5, single ? -8388607.5 : -4503599627370495.5,
            single ? 8388608 : 4503599627370496, single ? float.MaxValue : double.MaxValue };
        var random = new Random(467);
        for (int i = 0; i < 12; i++)
        {
            var bytes = new byte[8];
            random.NextBytes(bytes);
            values.Add(single ? BitConverter.ToSingle(bytes, 0) : BitConverter.ToDouble(bytes, 0));
        }
        var body = new StringBuilder($"{type}[] inputs=[{string.Join(",", values.Select(Literal))}];");
        var members = new StringBuilder($"static bool Same({type} a,{type} b)=>(a==b||{type}.IsNaN(a)&&{type}.IsNaN(b))&&(a!=0||{type}.IsNegative(a)=={type}.IsNegative(b));");
        var operations = new[] { "Floor", "Ceiling", "Truncate", "Round", "Abs", "Sqrt" };
        for (int operation = 0; operation < operations.Length; operation++)
        {
            var name = operations[operation];
            var expected = values.Select(x => Literal(Expected(name, x)));
            body.Append($"{type}[] expected{operation}=[{string.Join(",", expected)}];");
            members.Append($"[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static {type} {name}({type} x)=>{math}.{name}(x);");
        }
        body.Append("for(int i=0;i<inputs.Length;i++){");
        for (int i = 0; i < operations.Length; i++)
            body.Append($"if(!Same({operations[i]}(inputs[i]),expected{i}[i]))return {10 + i};");
        body.Append($"if(!{type}.IsNaN(inputs[i])&&{math}.Sign(inputs[i])!=(inputs[i]<0?-1:inputs[i]>0?1:0))return 19;");
        body.Append($"if(!{type}.IsNaN({math}.Min(inputs[i],{type}.NaN))||!{type}.IsNaN({math}.Max({type}.NaN,inputs[i])))return 20;}}");
        body.Append($"if(!{type}.IsNegative({math}.Min(inputs[0],inputs[1]))||{type}.IsNegative({math}.Max(inputs[1],inputs[0])))return 21;");
        body.Append("ReadOnlySpan<double> view=[double.Sqrt(4),double.Round(2.5)];ReadOnlySpan<int> signs=[double.Sign(-3)];ReadOnlySpan<bool> negative=[double.IsNegative(-0.0)];if(view[0]!=2||view[1]!=2||signs[0]!=-1||!negative[0])return 22;return 7;");
        return Source(body.ToString(), members.ToString());

        double Expected(string name, double value) => single ? name switch
        {
            "Floor" => MathF.Floor((float)value), "Ceiling" => MathF.Ceiling((float)value),
            "Truncate" => MathF.Truncate((float)value), "Round" => MathF.Round((float)value),
            "Abs" => MathF.Abs((float)value), "Sqrt" => MathF.Sqrt((float)value), _ => throw new InvalidOperationException()
        } : name switch
        {
            "Floor" => Math.Floor(value), "Ceiling" => Math.Ceiling(value), "Truncate" => Math.Truncate(value),
            "Round" => Math.Round(value), "Abs" => Math.Abs(value), "Sqrt" => Math.Sqrt(value), _ => throw new InvalidOperationException()
        };

        string Literal(double value) => double.IsNaN(value) ? type + ".NaN" : double.IsPositiveInfinity(value) ? type + ".PositiveInfinity"
            : double.IsNegativeInfinity(value) ? type + ".NegativeInfinity"
            : single ? ((float)value).ToString("R", CultureInfo.InvariantCulture) + "f" : value.ToString("R", CultureInfo.InvariantCulture) + "d";
    }

    [WindowsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Native_math_matches_independent_host_at_ieee_boundaries(bool single)
    {
        var source = BoundarySource(single);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var interpreted = compilation.InterpretWithResources();
        Assert.Equal(7, interpreted.ExitCode);
        Assert.Equal(interpreted.AllocationCount, interpreted.DropCount);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "math.exe"), optimize: true);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("MathF.Sign(float.NaN)")]
    [InlineData("Math.Sign(double.NaN)")]
    public async Task Native_sign_of_nan_panics_with_exit_70(string expression)
    {
        var compilation = FrontendTests.Compile(Source("return " + expression + ";"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "nan.exe"), optimize: true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
