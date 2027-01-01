using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NumericInferenceTests
{
    private const string First = "static T First<T>(T first,T second)=>first;";
    private const string Kinds = "static int Kind(byte x)=>1;static int Kind(sbyte x)=>2;static int Kind(short x)=>3;static int Kind(ushort x)=>4;static int Kind(char x)=>5;static int Kind(int x)=>6;static int Kind(uint x)=>7;static int Kind(long x)=>8;static int Kind(ulong x)=>9;static int Kind(nint x)=>10;static int Kind(nuint x)=>11;static int Kind(float x)=>12;static int Kind(double x)=>13;";
    private static string Source(string body, string methods = First, string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + methods + Kinds + "}";
    private static object[] Case(string name, string body, string methods = First, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var (name, left, right, kind) in new[]
        {
            ("byte_int", "(byte)7", "0", 6), ("int_byte", "7", "(byte)0", 6),
            ("sbyte_short", "(sbyte)7", "(short)0", 3), ("char_ushort", "(char)7", "(ushort)0", 4),
            ("uint_long", "7u", "0L", 8), ("long_uint", "7L", "0u", 8),
            ("nint_long", "(nint)7", "0L", 8), ("nuint_ulong", "(nuint)7", "0UL", 9),
            ("int_float", "7", "0f", 12), ("float_int", "7f", "0", 12),
            ("float_double", "7f", "0d", 13), ("double_float", "7d", "0f", 13),
            ("ulong_double", "7UL", "0d", 13), ("conditional", "true?7f:0f", "0d", 13),
            ("switch", "0 switch{0=>7f,_=>0f}", "0d", 13)
        }) yield return Case(name, $"return Kind(First({left},{right}))=={kind}?7:1;");
        yield return Case("three_bounds", "return Kind(Read((byte)7,0L,0d))==13?7:1;", "static T Read<T>(T a,T b,T c)=>a;");
        yield return Case("named_once", "int trace=0;var value=First(second:NextDouble(ref trace,2),first:NextInt(ref trace,1));return Kind(value)==13&&value==1&&trace==21?7:1;", First+"static int NextInt(ref int t,int n){t=t*10+n;return n;}static double NextDouble(ref int t,int n){t=t*10+n;return n;}");
        yield return Case("tuple_literal", "return Kind(Read((7,0d)))==13?7:1;", "static T Read<T>((T a,T b) pair)=>pair.a;");
        yield return Case("tuple_value", "var pair=(7,0d);return Kind(Read(pair))==13?7:1;", "static T Read<T>((T a,T b) pair)=>pair.a;");
        yield return Case("nested_tuple", "return Kind(Read(((byte)7,(0L,true))))==8?7:1;", "static T Read<T>((T a,(T b,bool flag) tail) pair)=>pair.a;");
        yield return Case("tuple_context", "return Kind(Read((7,0d,new(){Value=1})))==13?7:1;", "static T Read<T>((T a,T b,Leaf leaf) pair)=>pair.a;", "class Leaf{public int Value;}", 1);
        yield return Case("delegate_then_number", "Func<double,double> next=Step;return Apply(next,1)>1?7:1;", "static double Step(double x)=>Math.BitIncrement(x);static T Apply<T>(Func<T,T> f,T x)=>f(x);");
        yield return Case("number_then_delegate", "Func<double,double> next=Step;return Apply(1,next)>1?7:1;", "static double Step(double x)=>Math.BitIncrement(x);static T Apply<T>(T x,Func<T,T> f)=>f(x);");
        yield return Case("array_exact_bound", "double[] values=[0];return Kind(Read(7,values))==13?7:1;", "static T Read<T>(T x,T[] values)=>x;", allocations: 1);
        yield return Case("ref_exact_bound", "double value=0;var result=Read(7,ref value);return Kind(result)==13&&value==7?7:1;", "static T Read<T>(T x,ref T value)where T:unmanaged{value=x;return value;}");
        yield return Case("out_exact_bound", "Read(7,out double value);return Kind(value)==13&&value==7?7:1;", "static void Read<T>(T x,out T value){value=x;}");
        yield return Case("out_var", "Read(7f,out var value);return Kind(value)==12?7:1;", "static void Read<T>(T x,out T value){value=x;}");
        yield return Case("omitted_in_scalars", "return Kind(Read(7,0d))==13?7:1;", "static T Read<T>(in T a,in T b)where T:unmanaged=>a;");
        yield return Case("omitted_in_tuple", "return Kind(Read((7,0d)))==13?7:1;", "static T Read<T>(in (T a,T b) pair)where T:unmanaged=>pair.a;");
        yield return Case("explicit_lambda_input", "return Kind(Apply(7,(double x)=>x))==13?7:1;", "static T Apply<T>(T x,Func<T,T> f)=>f(x);");
        yield return Case("lambda_output", "return Kind(Read(7,()=>0L))==8?7:1;", "static T Read<T>(T x,Func<T> f)=>x;");
        yield return Case("method_group_output", "return Kind(Read(7,Zero))==13?7:1;", "static T Read<T>(T x,Func<T> f)=>x;static double Zero()=>0;");
        yield return Case("callback_input", "return Map((byte)7,0,x=>Kind(x))==6?7:1;", "static U Map<T,U>(T a,T b,Func<T,U> f)=>f(a);");
        yield return Case("callback_dependency", "return Kind(Read(0,x=>7d,()=>true))==13?7:1;", "static T Read<T,U>(T x,Func<U,T> f,Func<U> create)=>f(create());");
        yield return Case("callback_cycle_with_bound", "return Read(0,x=>true,flag=>7);", "static T Read<T,U>(T x,Func<T,U> f,Func<U,T> g)=>g(f(x));");
        yield return Case("nullable_payload", "return Kind(Read((int?)7,(long?)0).Value)==8?7:1;", "static T? Read<T>(T? a,T? b)where T:struct=>a;");
        yield return Case("local", "static T Read<T>(T a,T b)=>a;return Kind(Read(7,0d))==13?7:1;");
        yield return Case("instance", "Reader reader=new();return Kind(reader.Read(7,0d))==13?7:1;", types: "struct Reader{public T Read<T>(T a,T b)=>a;}");
        yield return Case("generic_owner", "return Kind(Reader<bool>.Read(7,0d))==13?7:1;", types: "struct Reader<S>{public static T Read<T>(T a,T b)=>a;}");
        yield return Case("extension", "return Kind(7d.Read(0))==13?7:1;", types: "static class Extensions{public static T Read<T>(this T a,T b)=>a;}");
        yield return Case("extension_static", "return Kind(Extensions.Read(7,0d))==13?7:1;", types: "static class Extensions{public static T Read<T>(this T a,T b)=>a;}");
        yield return Case("overload_conversion", "return Read(7,0d)==1?7:0;", "static int Read<T>(T a,T b)=>7;static int Read(double a,double b)=>1;static int Read(float a,float b)=>0;");
        yield return Case("constraints", "return Read(7,0d);", "static int Read<T>(T a,T b)where T:class=>0;static int Read(double a,double b)=>7;");
        yield return Case("optional_default", "return Kind(Read(7d))==13?7:1;", "static T Read<T>(T a,T b=default)where T:unmanaged=>a;");
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Numeric_bounds_types_binding_and_resources_match_csharp(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Invalid()
    {
        yield return [Source("First(7,0u);return 0;")];
        yield return [Source("First(7,0UL);return 0;")];
        yield return [Source("First((byte)7,(sbyte)0);return 0;")];
        yield return [Source("First((char)7,(short)0);return 0;")];
        yield return [Source("int n=0;Read(7d,ref n);return 0;", "static void Read<T>(T x,ref T n){}")];
        yield return [Source("byte n=0;Read(7,ref n);return 0;", "static void Read<T>(T x,ref T n){}")];
        yield return [Source("int n=0;Read(7d,in n);return 0;", "static void Read<T>(T x,in T n){}")];
        yield return [Source("var pair=(7,0d);Read(in pair);return 0;", "static void Read<T>(in (T a,T b) pair){}")];
        yield return [Source("Read(7d,out int n);return 0;", "static void Read<T>(T x,out T n){n=x;}")];
        yield return [Source("Read(7,(byte[])[]);return 0;", "static void Read<T>(T x,T[] n){}")];
        yield return [Source("Read(7d,(int[])[]);return 0;", "static void Read<T>(T x,ReadOnlySpan<T> n){}")];
        yield return [Source("Read(new List<int>(),new List<double>());return 0;", "static void Read<T>(List<T> a,List<T> b){}")];
        yield return [Source("Read((int[])[],(double[])[]);return 0;", "static void Read<T>(T[] a,T[] b){}")];
        yield return [Source("Apply(7d,(int x)=>x);return 0;", "static T Apply<T>(T x,Func<T,T> f)=>f(x);")];
        yield return [Source("Func<int,double,double> f=First;return 0;")];
        yield return [Source("return (7).Read(0d);", types: "static class Extensions{public static int Read<T>(this T a,T b)=>0;}")];
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public void No_common_candidate_and_exact_bound_conflicts_remain_errors(string source)
    {
        var reference = CSharpCompilation.Create("InvalidNumericInference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_inferred_calls_keep_precise_types_and_evaluation_order(bool optimize)
    {
        var source = Source("int trace=0;var result=First(second:NextDouble(ref trace,2),first:NextInt(ref trace,1));Func<double,double> next=Math.BitIncrement;return Kind(result)==13&&result==1&&trace==21&&Apply(next,1)>1&&Kind(Read(0,x=>7d,()=>true))==13?7:1;",
            First+"static int NextInt(ref int t,int n){t=t*10+n;return n;}static double NextDouble(ref int t,int n){t=t*10+n;return n;}static T Apply<T>(Func<T,T> f,T x)=>f(x);static T Read<T,U>(T x,Func<U,T> f,Func<U> create)=>f(create());");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "inference.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(built.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
