using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchConversionTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using Sharpest;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0, int expected = 7) =>
        [name, Source(body, methods, types), allocations, expected];
    private const string Number = "struct N{public int Value;public N(int value){Value=value;}public static implicit operator int(N value)=>value.Value;}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("widen_first", "int key=0;var value=key switch{0=>(byte)7,_=>1000};return value;");
        yield return Case("widen_last", "int key=1;var value=key switch{0=>1000,_=>(byte)7};return value;");
        yield return Case("user_first", "int key=0;var value=key switch{0=>new N(7),_=>1000};return value;", types: Number);
        yield return Case("user_last", "int key=1;var value=key switch{0=>1000,_=>new N(7)};return value;", types: Number);
        yield return Case("three_arms", "int key=0;var value=key switch{0=>new A(),1=>new B(),_=>new C()};return value.Value;", types: "struct A{public static implicit operator C(A value)=>new(){Value=7};}struct B{public static implicit operator C(B value)=>new();}struct C{public int Value;}");
        yield return Case("overload_natural", "int key=0;byte small=7;return Pick(key switch{0=>small,_=>1});", "static int Pick(int value)=>value;static int Pick(byte value)=>0;");
        yield return Case("nullable_left_null", "int key=1;var value=key switch{0=>null,_=>(int?)7};return value.Value;");
        yield return Case("default_first", "int key=1;var value=key switch{0=>default,_=>7};return value;");
        yield return Case("nullable_widen", "int key=0;byte? small=7;int? other=null;var value=key switch{0=>small,_=>other};return value.Value;");
        yield return Case("tuple_widen", "int key=0;var value=key switch{0=>((byte)3,4),_=>(1000,0)};return value.Item1+value.Item2;");

        yield return Case("tuple_names", "int key=0;(int first,int common) a=(3,4);(int other,int common) b=(0,0);var value=key switch{0=>a,_=>b};return value.Item1+value.common;");
        yield return Case("selector_guard_once", "int trace=0;var value=Key(ref trace) switch{0 when Guard(ref trace,2)=>new N(7),_=>1000};return trace==12?value:0;", "static int Key(ref int trace){trace=trace*10+1;return 0;}static bool Guard(ref int trace,int n){trace=trace*10+n;return true;}", Number);
        yield return Case("target_third_type", "int key=0;int value=key switch{0=>new A(),_=>new B()};return value;", types: "struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("target_constants", "bool key=true;byte value=key switch{true=>7,false=>0};return value;");
        yield return Case("target_conversion_priority", "bool key=true;N value=key switch{true=>(byte)7,false=>1000};return value.Value;", types: "struct N{public int Value;public static implicit operator N(byte value)=>new(){Value=3};public static implicit operator N(int value)=>new(){Value=7};}", expected: 7);
        yield return Case("positional", "var value=(3,4) switch{(var first,var second)=>new N(first+second)};return value;", types: Number);
        yield return Case("positional_widen", "(int,int) key=(0,7);var value=key switch{(0,var captured)=>(byte)captured,_=>1000};return value;");
        yield return Case("nullable_selector", "int? key=7;var value=key switch{null=>1000,int n=>new N(n)};return value;", types: Number);
        yield return Case("variant_selector", "Option<int> key=Option<int>.Some(7);var value=key switch{{IsSome:true,Value:var n}=>new N(n),_=>1000};return value;", types: Number);
        yield return Case("generic_direction", "return Read(new N(),0);", "static int Read<T>(T input,int key)where T:I<T>{var value=key switch{0=>input,_=>1000};return value;}", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("owned_selected", "int key=0;var value=key switch{0=>new N(){Child=new Leaf(){Value=7}},_=>1000};return value;", types: "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("owned_skipped", "int key=1;var value=key switch{0=>new N(){Child=new Leaf()},_=>7};return value;", types: "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}");
        yield return Case("arm_out_scope", "int key=0;var value=key switch{0 when Make(out int n)=>new N(n),_=>1000};return value;", "static bool Make(out int n){n=7;return true;}", Number);
        yield return Case("tuple_widen_names", "int key=0;(byte first,int common) a=(3,4);(int other,int common) b=(1000,0);var value=key switch{0=>a,_=>b};return value.Item1+value.common;");
        yield return Case("generic_owner", "Box<N> box=new();return box.Read(new N(),0);", types: "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}struct Box<T>where T:I<T>{public int Read(T input,int key){var value=key switch{0=>input,_=>1000};return value;}}");
        yield return Case("generic_target_frozen", "return Read(new N(),new N(),0);", "static int Read<T,U>(T first,U second,int key)where T:I<T>where U:I<U> =>key switch{0=>first,_=>second};", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;}");
        yield return Case("target_unrelated", "int key=0;A value=key switch{0=>new A(){Value=7},_=>new B()};return value.Value;", types: "struct A{public int Value;public static implicit operator B(A value)=>new();}struct B{public static implicit operator A(B value)=>new();}");
        yield return Case("method_group", "int key=0;Func<int> read=key switch{0=>Seven,_=>Zero};return read();", "static int Seven()=>7;static int Zero()=>0;");
        yield return Case("lambda", "int key=0;Func<int> read=key switch{0=>static()=>7,_=>static()=>0};return read();");
        yield return Case("delegate_natural", "int key=0;Func<int> first=Seven;var read=key switch{0=>first,_=>Zero};return read();", "static int Seven()=>7;static int Zero()=>0;");
        yield return Case("nested_conditional", "int key=0;bool flag=true;var value=key switch{0=>flag?new A():new B(),_=>0};return value;", types: "struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("nested_switch", "int key=0,other=0;var value=key switch{0=>other switch{0=>new N(7),_=>1000},_=>0};return value;", types: Number);
        yield return Case("tuple_output_once", "int key=0;var value=key switch{0=>(Make(out int n),n),_=>(1000,0)};return value.Item1+value.Item2;", "static N Make(out int n){n=4;return new N(3);}", Number);
        yield return Case("deferred_output_scope", "int key=0;(N,int) value=key switch{0=>(new(Make(out int n)),n),_=>(new(0),0)};return value.Item1.Value+value.Item2;", "static int Make(out int n){n=4;return 3;}", "struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("owned_in", "int key=0;N first=new(){Child=new Leaf(){Value=7}};var value=key switch{0=>first,_=>1000};return value==7?first.Child.Value:0;", types: "struct N{public Leaf Child;public static implicit operator int(in N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("borrowed_arrays", "int key=0;int[] first=[7],second=[0];ReadOnlySpan<int> value=key switch{0=>first,_=>second};return value[0]+second[0];", allocations: 2);
        yield return Case("borrowed_overload", "int key=0;int[] first=[7],second=[0];int result=Pick(key switch{0=>first,_=>second});return result==7?first[0]:0;", "static int Pick(ReadOnlySpan<int> value)=>value[0];static int Pick(bool value)=>0;", allocations: 2);
        yield return Case("conditional_nullable_target", "int? key=Next(true);return key switch{int value=>value,null=>0};", "static int? Next(bool present)=>present?7:null;");
        yield return Case("conditional_nullable_target_reversed", "int? key=Next(false);return key switch{int value=>value,null=>0};", "static int? Next(bool missing)=>missing?null:7;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Result_types_and_conversions_match_csharp(string name, string source, int allocations, int expected)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is
        "target_conversion_priority" or "generic_direction" or "deferred_output_scope" or "owned_selected")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], row[3], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_results_preserve_conversion_and_cleanup(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int key=0;N first=new(){Child=new Leaf(){Value=7}};var value=key switch{0=>first,_=>1000};return first.Child.Value;", "")]
    [InlineData("return 0;", "static int Bad(in N first,int key){var value=key switch{0=>first,_=>1000};return value;}")]
    public void Natural_result_conversions_preserve_ownership(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("int key=0;(byte first,int common) a=(3,4);(int other,int common) b=(1000,0);var value=key switch{0=>a,_=>b};return value.other;", "")]
    [InlineData("int key=0;int output;var value=key switch{0=>Make(out output),_=>1000};return output;", "")]
    [InlineData("int key=0;var value=key switch{0=>new A(),_=>new B()};return 0;", "struct A{public static implicit operator B(A value)=>new();}struct B{public static implicit operator A(B value)=>new();}")]
    [InlineData("int key=0;var value=key switch{0=>(byte)7,_=>'a'};return 0;", "")]
    [InlineData("int key=0;var value=key switch{0=>((byte)3,4),_=>(1000,(byte)0)};return 0;", "")]
    [InlineData("int key=0;var value=key switch{0=>new N(),_=>7};return 0;", "struct N{public static explicit operator int(N value)=>7;}")]
    [InlineData("int key=0;(int first,int common) a=(3,4);(int other,int common) b=(0,0);var value=key switch{0=>a,_=>b};return value.first;", "")]
    public void Missing_or_ambiguous_natural_types_are_rejected(string body, string types)
    {
        var source = Source(body, "static int Make(out int output){output=7;return 7;}", types);
        var reference = CSharpCompilation.Create("InvalidSwitchConversion",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
