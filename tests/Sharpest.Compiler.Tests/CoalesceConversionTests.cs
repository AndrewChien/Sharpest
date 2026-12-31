using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CoalesceConversionTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];
    private const string Number = "struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value};}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("default_context", "int? value=null;return (value??default)+7;");
        yield return Case("null_context", "int? value=null;return (value??null).HasValue?0:7;");
        yield return Case("generic_plain_numeric", "return Read<N>();", "static int Read<T>()where T:unmanaged{int? value=7;return value??0;}", "struct N{}");
        yield return Case("byte_wider_present", "byte? value=7;int fallback=1000;return value??fallback;");
        yield return Case("byte_wider_empty", "byte? value=null;int fallback=7;return value??fallback;");
        yield return Case("byte_wide_constant", "byte? value=7;return (value??1000)==7?7:0;");
        yield return Case("byte_constant_prefers_payload", "byte? value=null;return Pick(value??7);", "static int Pick(byte value)=>value;static int Pick(int value)=>0;");
        yield return Case("char_wider", "char? value=(char)7;return value??1000;");
        yield return Case("nullable_widen_present", "byte? value=7;int? fallback=1000;return (value??fallback).Value;");
        yield return Case("nullable_widen_empty", "byte? value=null;int? fallback=7;return (value??fallback).Value;");
        yield return Case("nullable_widen_both_empty", "char? value=null;int? fallback=null;return (value??fallback).HasValue?0:7;");
        yield return Case("int_prefers_payload", "int? value=null;byte fallback=7;return Pick(value??fallback);", "static int Pick(int value)=>value;static int Pick(byte value)=>0;");
        yield return Case("checked_widen", "byte? value=7;int fallback=1000;return checked(value??fallback);");
        yield return Case("right_to_value", "N? value=null;return (value??7).Value;", types: Number);
        yield return Case("right_to_value_lazy", "N? value=new N(){Value=7};return (value??Bad()).Value;", "static int Bad()=>1/Zero();static int Zero()=>0;", Number);
        yield return Case("value_to_right", "N? value=new N(){Value=7};return value??1000;", types: "struct N{public int Value;public static implicit operator int(N value)=>value.Value;}");
        yield return Case("value_to_right_empty", "N? value=null;return value??7;", types: "struct N{public static implicit operator int(N value)=>0;}");
        yield return Case("nullable_to_right", "N? value=new N(){Value=3};return value??1000;", types: "struct N{public int Value;public static implicit operator int(N? value)=>7;}");
        yield return Case("nullable_to_right_empty", "N? value=null;return value??7;", types: "struct N{public static implicit operator int(N? value)=>0;}");
        yield return Case("right_to_nullable", "A? value=null;B fallback=new();var result=value??fallback;return result.Value.Value;", types: "struct A{public int Value;public static implicit operator A?(B value)=>new A(){Value=7};}struct B{}");
        yield return Case("right_to_nullable_null", "A? value=null;B fallback=new();var result=value??fallback;return result.HasValue?0:7;", types: "struct A{public static implicit operator A?(B value)=>null;}struct B{}");
        yield return Case("right_to_value_priority", "A? value=null;B fallback=new();var result=value??fallback;return result.Value;", types: "struct A{public int Value;public static implicit operator A(B value)=>new(){Value=7};public static implicit operator A?(B value)=>new A(){Value=0};}struct B{}");
        yield return Case("right_to_nullable_priority", "A? value=new A(){Value=7};B fallback=new();var result=value??fallback;return result.Value.Value;", types: "struct A{public int Value;public static implicit operator A?(B value)=>new A(){Value=0};public static implicit operator B(A value)=>new();}struct B{}");
        yield return Case("present_source_once", "int calls=0;return (Make(ref calls)??1000)==7&&calls==1?7:0;", "static byte? Make(ref int calls){calls++;return 7;}");
        yield return Case("empty_source_and_fallback_order", "int trace=0;int result=Make(ref trace)??Fallback(ref trace);return trace==12?result:0;", "static byte? Make(ref int trace){trace=trace*10+1;return null;}static int Fallback(ref int trace){trace=trace*10+2;return 7;}");
        yield return Case("left_snapshot", "byte? value=7;return value??Replace(ref value);", "static int Replace(ref byte? value){value=0;return 0;}");
        yield return Case("nested_right_associative", "byte? first=null;char? second=(char)7;int fallback=1000;return first??second??fallback;");
        yield return Case("tuple_variable_widen", "(byte,int)? value=((byte)3,4);(int,int) fallback=(1000,0);var result=value??fallback;return result.Item1+result.Item2;");
        yield return Case("tuple_literal_widen", "(byte,int)? value=((byte)3,4);var result=value??(1000,0);return result.Item1+result.Item2;");
        yield return Case("tuple_literal_empty", "(byte,int)? value=null;int first=3;var result=value??(first,4);return result.Item1+result.Item2;");
        yield return Case("tuple_literal_constant_prefers_payload", "(byte,int)? value=null;return Pick(value??(3,4));", "static int Pick((byte,int) value)=>value.Item1+value.Item2;static int Pick((int,int) value)=>0;");
        yield return Case("tuple_literal_nested", "((byte,int),int)? value=(((byte)3,4),0);var result=value??((1000,0),0);return result.Item1.Item1+result.Item1.Item2;");
        yield return Case("tuple_literal_ordered", "(byte,int)? value=null;int trace=0;var result=value??(First(ref trace),Second(ref trace));return trace==12?result.Item1+result.Item2:0;", "static int First(ref int trace){trace=trace*10+1;return 3;}static int Second(ref int trace){trace=trace*10+2;return 4;}");
        yield return Case("tuple_literal_lazy", "(byte,int)? value=((byte)3,4);var result=value??(Bad(),0);return result.Item1+result.Item2;", "static int Bad()=>1/Zero();static int Zero()=>0;");
        yield return Case("tuple_literal_context", "(N,int)? value=null;var result=value??(new(7),0);return result.Item1.Value;", types: "struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("value_before_nullable_conversion", "N? value=new N();return value??1000;", types: "struct N{public static implicit operator int(N value)=>7;public static implicit operator int(N? value)=>0;}");
        yield return Case("owned_class_to_result", "Leaf? value=new Leaf(){Value=7};N result=value??new N();return result.Value;", types: "struct N{public int Value;public static implicit operator N(Leaf value)=>new(){Value=value.Value};}", allocations: 1);
        yield return Case("generic_numeric", "return Read<bool>(7,1000);", "static int Read<T>(byte? value,int fallback)=>value??fallback;");
        yield return Case("generic_right_conversion", "int? value=null;return Read(value,new N());", "static int Read<T>(int? value,T fallback)where T:I<T> =>value??fallback;", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;}");
        yield return Case("generic_nullable_rule_frozen", "int? value=null;return Read(value,new N()).Value;", "static int? Read<T>(int? value,T fallback)where T:I<T> =>value??fallback;", "interface I<T>where T:I<T>{static abstract implicit operator int?(T value);}struct N:I<N>{public static implicit operator int?(N value)=>7;public static implicit operator int(N value)=>0;}");
        yield return Case("generic_left_conversion", "N? value=new N(){Value=7};return Read(value,1000);", "static int Read<T>(T? value,int fallback)where T:struct,I<T> =>value??fallback;", "interface I<T>where T:struct,I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public int Value;public static implicit operator int(N value)=>value.Value;}");
        yield return Case("generic_rule_frozen", "byte? value=7;return Read(value,new N()).Value;", "static T Read<T>(byte? value,T fallback)where T:I<T> =>value??fallback;", "interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N:I<N>{public int Value;public static implicit operator N(int value)=>new(){Value=value};public static implicit operator byte(N value)=>0;}");
        yield return Case("generic_owner_rule_frozen", "Box<N> box=new();return box.Read(7,new N()).Value;", types: "interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N:I<N>{public int Value;public static implicit operator N(int value)=>new(){Value=value};public static implicit operator byte(N value)=>0;}struct Box<T>where T:I<T>{public T Read(byte? value,T fallback)=>value??fallback;}");
        yield return Case("generic_conversion_identity", "byte? value=7;return Read<N<int>>(value,new N<int>()).Value;", "static T Read<T>(byte? value,T fallback)where T:I<T> =>value??fallback;", "interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N<V>:I<N<V>>{public int Value;public static implicit operator N<V>(int value)=>new(){Value=value};public static implicit operator N<V>(byte value)=>new(){Value=0};}");
        yield return Case("static_local", "static int Read(byte? value,int fallback)=>value??fallback;return Read(7,1000);");
        yield return Case("lambda", "Func<byte?,int,int> read=static (value,fallback)=>value??fallback;return read(7,1000);");
        yield return Case("owned_left_to_result", "N? value=new N(){Child=new Leaf(){Value=7}};return value??1000;", types: "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("owned_empty_fallback", "N? value=null;return value??Make();", "static int Make(){Leaf value=new(){Value=7};return value.Value;}", "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}", 1);
        yield return Case("owned_right_conversion", "N? value=null;N result=value??new Leaf(){Value=7};return result.Child.Value;", types: "struct N{public Leaf Child;public static implicit operator N(Leaf value)=>new(){Child=value};}", allocations: 1);
        yield return Case("owned_skipped_fallback", "N? value=new N(){Child=new Leaf(){Value=7}};N result=value??new Leaf(){Value=0};return result.Child.Value;", types: "struct N{public Leaf Child;public static implicit operator N(Leaf value)=>new(){Child=value};}", allocations: 1);
        yield return Case("owned_nullable_conversion", "N? value=new N(){Child=new Leaf(){Value=0}};return value??1000;", types: "struct N{public Leaf Child;public static implicit operator int(N? value){N taken=(N)value;return taken.Child.Value+7;}}", allocations: 1);
        yield return Case("borrowed_conversion_input", "N? value=new N(){Child=new Leaf(){Value=7}};return value??1000;", types: "struct N{public Leaf Child;public static implicit operator int(in N value)=>value.Child.Value;}", allocations: 1);
        yield return Case("out_lazy", "byte? value=7;int output;return (value??Fallback(out output))==7?7:0;", "static int Fallback(out int output){output=0;return 0;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Selection_conversions_and_resources_match_csharp(string name, string source, int allocations)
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
    [InlineData("int? value=null;bool fallback=true;return value??fallback?7:0;")]
    [InlineData("byte? value=null;char fallback='x';var result=value??fallback;return 0;")]
    [InlineData("int? value=null;byte result=value??1000;return result;")]
    [InlineData("N? value=null;return value??7;")]
    [InlineData("int value=7;return value??1000;")]
    [InlineData("int? value;return value??7;")]
    public void Invalid_or_uninitialized_coalescing_is_rejected(string body)
    {
        var source = Source(body, types: "struct N{}");
        var reference = CSharpCompilation.Create("InvalidCoalesce",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), item => item.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("N? value=new N(){Child=new Leaf(){Value=7}};int result=value??1000;return ((N)value).Child.Value;")]
    [InlineData("N? value=null;return Bad(in value);", "static int Bad(in N? value)=>value??1000;")]
    [InlineData("byte? value=7;int output;int result=value??Fallback(out output);return output;", "static int Fallback(out int output){output=7;return output;}")]
    public void Ownership_and_conditional_initialization_remain_enforced(string body, string methods = "")
    {
        var compilation = FrontendTests.Compile(Source(body, methods, "struct N{public Leaf Child;public static implicit operator int(N value)=>value.Child.Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, item => item.Code.StartsWith("OWN", StringComparison.Ordinal) || item.Code == "SHP2001");
    }

    [Fact]
    public void Borrowed_result_cannot_escape_consumed_nullable_storage()
    {
        const string types = "struct N{public int[] Values;public static implicit operator ReadOnlySpan<int>(in N value)=>value.Values;}";
        var compilation = FrontendTests.Compile(Source("return 0;", "static ReadOnlySpan<int> Bad(){N? value=new N(){Values=new[]{7}};return value??ReadOnlySpan<int>.Empty;}", types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, item => item.Code == "SHP3010");
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is
        "nullable_widen_present" or "empty_source_and_fallback_order" or "generic_rule_frozen" or "tuple_literal_ordered" or
        "owned_skipped_fallback" or "owned_nullable_conversion")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_conversions_keep_lazy_branches(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
