using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalConversionTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    private const string Number = "struct N{public int Value;public N(int value){Value=value;}public static implicit operator int(N value)=>value.Value;}";
    private const string BothNumbers = "struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator int(B value)=>0;}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("left_to_right", "bool flag=true;var result=flag?new N(7):1000;return result;", types: Number);
        yield return Case("right_to_left", "bool flag=false;var result=flag?1000:new N(7);return result;", types: Number);
        yield return Case("left_to_right_skipped", "bool flag=false;return flag?new N(0):7;", types: Number);
        yield return Case("byte_natural_int", "bool flag=true;byte value=7;return Pick(flag?value:1);", "static int Pick(int value)=>value;static int Pick(byte value)=>0;");
        yield return Case("target_assignment", "bool flag=true;int result=flag?new A():new B();return result;", types: BothNumbers);
        yield return Case("target_numeric_third_type", "bool flag=true;byte value=7;char other='x';int result=flag?value:other;return result;");
        yield return Case("natural_before_target", "bool flag=true;byte value=7;int other=1000;N result=flag?value:other;return result.Value;", types: "struct N{public int Value;public static implicit operator N(byte value)=>new(){Value=0};public static implicit operator N(int value)=>new(){Value=value};}");
        yield return Case("target_unrelated", "bool flag=true;N result=flag?new A():new B();return result.Value;", types: "struct A{}struct B{}struct N{public int Value;public static implicit operator N(A value)=>new(){Value=7};public static implicit operator N(B value)=>new(){Value=0};}");
        yield return Case("target_parameter", "bool flag=true;return Read(flag?new A():new B());", "static int Read(int value)=>value;", BothNumbers);
        yield return Case("target_constructor", "bool flag=true;N value=new(flag?new A():new B());return value.Value;", types: BothNumbers+"struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("target_return", "return Read(true);", "static int Read(bool flag)=>flag?new A():new B();", BothNumbers);
        yield return Case("nullable_left_null", "bool flag=false;var result=flag?null:(int?)7;return result.Value;");
        yield return Case("nullable_right_null", "bool flag=true;var result=flag?(int?)7:null;return result.Value;");
        yield return Case("nullable_left_default", "bool flag=false;var result=flag?default:(int?)7;return result.Value;");
        yield return Case("nullable_widen", "bool flag=true;byte? first=7;int? second=null;var result=flag?first:second;return result.Value;");
        yield return Case("enum_zero_right", "bool flag=true;var result=flag?E.Seven:0;return (int)result;", types: "enum E{Seven=7}");
        yield return Case("enum_zero_left", "bool flag=false;var result=flag?0:E.Seven;return (int)result;", types: "enum E{Seven=7}");
        yield return Case("tuple_widen", "bool flag=true;var result=flag?((byte)3,4):(1000,0);return result.Item1+result.Item2;");
        yield return Case("tuple_names", "bool flag=true;(int first,int common) a=(3,4);(int other,int common) b=(1000,0);var result=flag?a:b;return result.Item1+result.common;");
        yield return Case("tuple_nested_names", "bool flag=true;((int first,int common),int) a=((3,4),0);((int other,int common),int) b=((1000,0),0);var result=flag?a:b;return result.Item1.Item1+result.Item1.common;");
        yield return Case("default_natural_before_target", "bool flag=true;N value=flag?default:3;return value.Value;", types: "struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value+7};}");
        yield return Case("condition_once", "int trace=0;var result=Choose(ref trace)?Make(ref trace):0;return trace==12?result:0;", "static bool Choose(ref int trace){trace=trace*10+1;return true;}static N Make(ref int trace){trace=trace*10+2;return new N(7);}", Number);
        yield return Case("skipped_panic", "bool flag=false;var result=flag?Bad():7;return result;", "static N Bad(){int zero=0;return new N(1/zero);}", Number);
        yield return Case("generic_direction", "return Read(new N(),true);", "static int Read<T>(T value,bool flag)where T:I<T>{var result=flag?value:1000;return result;}", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("generic_reverse_direction", "return Read(new N(),false);", "static int Read<T>(T value,bool flag)where T:I<T>{var result=flag?1000:value;return result;}", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("generic_target", "return Read(new N(),new N(),true);", "static int Read<T,U>(T first,U second,bool flag)where T:I<T>where U:I<U> =>flag?first:second;", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;}");
        yield return Case("local_function", "static int Read(bool flag){var result=flag?new N(7):0;return result;}return Read(true);", types: Number);
        yield return Case("lambda", "Func<bool,int> read=static flag=>flag?new N(7):0;return read(true);", types: Number);
        yield return Case("owned_selected_conversion", "bool flag=true;var result=flag?new N(){Child=new Leaf(){Value=7}}:1000;return result;", types: "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("owned_skipped_conversion", "bool flag=false;var result=flag?new N(){Child=new Leaf(){Value=0}}:7;return result;", types: "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}");
        yield return Case("nested_target", "bool first=true,second=true;int result=first?(second?new A():new B()):0;return result;", types: BothNumbers);
        yield return Case("target_new", "bool flag=true;N result=flag?new(7):new(0);return result.Value;", types: "struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("target_tuple", "bool flag=true;(int,int) result=flag?(new A(),0):(new B(),0);return result.Item1+result.Item2;", types: BothNumbers);
        yield return Case("generic_tuple", "return Read(new N(),true);", "static int Read<T>(T value,bool flag)where T:I<T>{var result=flag?(value,0):(1000,0);return result.Item1;}", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("generic_owner", "Box<N> box=new();return box.Read(new N(),true);", types: "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}struct Box<T>where T:I<T>{public int Read(T value,bool flag){var result=flag?value:1000;return result;}}");
        yield return Case("owned_in_conversion", "bool flag=true;N value=new(){Child=new Leaf(){Value=7}};var result=flag?value:0;return result==7?value.Child.Value:0;", types: "struct N{public Leaf Child;public static implicit operator int(in N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("owned_result", "bool flag=true;N result=flag?new A():new B();return result.Child.Value;", types: "struct A{}struct B{}struct N{public Leaf Child;public static implicit operator N(A value)=>new(){Child=new Leaf(){Value=7}};public static implicit operator N(B value)=>new(){Child=new Leaf(){Value=0}};}", allocations: 1);
        yield return Case("both_outputs", "bool flag=true;int output;var result=flag?Set(out output):Other(out output);return result==7?output:0;", "static N Set(out int value){value=7;return new N(7);}static int Other(out int value){value=0;return 0;}", Number);
        yield return Case("method_group_target", "bool flag=true;Func<int> read=flag?Seven:Zero;return read();", "static int Seven()=>7;static int Zero()=>0;");
        yield return Case("method_group_tuple_target", "bool flag=true;(Func<int>,int) pair=flag?(Seven,0):(Zero,0);return pair.Item1()+pair.Item2;", "static int Seven()=>7;static int Zero()=>0;");
        yield return Case("method_group_after_delegate", "bool flag=true;Func<int> first=Seven;var read=flag?first:Zero;return read();", "static int Seven()=>7;static int Zero()=>0;");
        yield return Case("lambda_target", "bool flag=true;Func<int> read=flag?(static()=>7):(static()=>0);return read();");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Types_conversions_and_resources_match_csharp(string name, string source, int allocations)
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

    [Theory]
    [InlineData("bool flag=true;N value=new(){Child=new Leaf(){Value=7}};int result=flag?value:0;return value.Child.Value;", "")]
    [InlineData("return 0;", "static int Bad(in N value,bool flag)=>flag?value:0;")]
    public void Conditional_conversions_do_not_bypass_ownership(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is
        "natural_before_target" or "generic_direction" or "target_tuple" or "owned_selected_conversion")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_conversions_keep_selection_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("bool flag=true;byte value=7;char other='x';var result=flag?value:other;return 0;", "")]
    [InlineData("bool flag=true;var result=flag?new A():new B();return 0;", "struct A{public static implicit operator B(A value)=>new();}struct B{public static implicit operator A(B value)=>new();}")]
    [InlineData("bool flag=true;byte result=flag?256:0;return result;", "")]
    [InlineData("bool flag=true;byte result=flag?7:0;return result;", "")]
    [InlineData("bool flag=true;var result=flag?new N():7;return 0;", "struct N{public static explicit operator int(N value)=>7;}")]
    [InlineData("bool flag=true;(int first,int same) a=(3,4);(int other,int same) b=(3,4);var result=flag?a:b;return result.first;", "")]
    [InlineData("bool flag=true;int output;int result=flag?Set(out output):0;return output;", "")]
    public void Invalid_or_conditionally_initialized_results_are_rejected(string body, string types)
    {
        var source = Source(body, "static int Set(out int value){value=7;return value;}", types);
        var reference = CSharpCompilation.Create("InvalidConditional",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
