using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NaturalReferenceDelegateTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ref_value", "var read=(ref int item)=>item+1;int value=6;return read(ref value);");
        yield return Case("ref_action", "var work=static (ref int item)=>{item++;};int value=6;work(ref value);return value;");
        yield return Case("in_value", "var read=(in int item)=>item;int value=7;return read(in value);");
        yield return Case("out_value", "var read=(out int item)=>item=7;read(out int value);return value;");
        yield return Case("out_action", "var work=(out int item)=>{item=7;};work(out int value);return value;");
        yield return Case("mixed_modes", "var work=(in int first,ref int second,out int result)=>{result=first+second;second=result;};int left=3,right=4;work(in left,ref right,out int answer);return answer==right?right:0;");
        yield return Case("named_single", "var read=(ref int item)=>item+1;int value=6;return read(arg:ref value);");
        yield return Case("named_multiple", "var read=(ref int first,int second)=>first+second;int value=3;return read(arg2:4,arg1:ref value);");
        yield return Case("method_ref", "var read=Read;int value=7;return read(ref value);", "static int Read(ref int value)=>value;");
        yield return Case("method_in", "var read=Read;int value=7;return read(in value);", "static int Read(in int value)=>value;");
        yield return Case("method_out", "var work=Create;work(out int value);return value;", "static void Create(out int value){value=7;}");
        yield return Case("generic_method", "var read=Read<int>;int value=7;return read(ref value);", "static T Read<T>(ref T value)where T:unmanaged=>value;");
        yield return Case("local_method", "static T Read<T>(in T value)where T:unmanaged=>value;var read=Read<int>;int value=7;return read(in value);");
        yield return Case("generic_argument", "var read=Keep((ref int item)=>item);int value=7;return read(ref value);", "static T Keep<T>(T value)=>value;");
        yield return Case("generic_group_argument", "var read=Keep(Read);int value=7;return read(ref value);", "static T Keep<T>(T value)=>value;static int Read(ref int value)=>value;");
        yield return Case("generic_body", "int value=0;return Forward(ref value);", "static int Read<T>(ref T value)=>7;static int Forward<T>(ref T value){var read=(ref T item)=>Read(ref item);return read(ref value);}");
        yield return Case("same_signature", "var first=(ref int left)=>left;var second=(ref int right)=>right+1;first=second;int value=6;return first(ref value);");
        yield return Case("group_lambda_identity", "var first=Read;var second=(ref int item)=>item;second=first;int value=7;return second(ref value);", "static int Read(ref int value)=>value;");
        yield return Case("owned_in", "var read=(in Leaf item)=>item.Value;Leaf leaf=new(){Value=7};return read(in leaf);", allocations: 1);
        yield return Case("owned_out", "var work=(out Leaf item)=>{item=new(){Value=7};};work(out Leaf leaf);return leaf.Value;", allocations: 1);
        yield return Case("borrowed_input", "var read=(ref int item,ReadOnlySpan<int> values)=>item+values[0];int value=3;int[] source=[4];return read(ref value,source);", allocations: 1);
        yield return Case("generic_body_keep", "int value=0;return Forward(ref value);", "static F Keep<F>(F value)=>value;static int Read<T>(ref T value)=>7;static int Forward<T>(ref T value){var read=Keep((ref T item)=>Read(ref item));return read(ref value);}");
        yield return Case("generic_identity", "int value=0;bool flag=false;return First(ref value)+Second(ref flag);", "static int First<T>(ref T value){var read=(ref T item)=>7;return read(ref value);}static int Second<T>(ref T value){var read=(ref T item)=>0;return read(ref value);}");
        yield return Case("static_constraint", "Number value=new();return Forward(ref value);", "static int Forward<T>(ref T value)where T:IRead<T>{var read=T.Read;return read(ref value);}", "interface IRead<T>where T:IRead<T>{static abstract int Read(ref T value);}struct Number:IRead<Number>{public static int Read(ref Number value)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_reference_parameters_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("var first=(ref int item)=>item;var second=(in int item)=>item;first=second;return 0;", "")]
    [InlineData("var read=(ref int item)=>item;Read target=read;return 0;", "delegate int Read(ref int item);")]
    [InlineData("var read=(ref int item)=>item;Func<int,int> target=read;return 0;", "")]
    [InlineData("var read=(ref int item)=>item;int value=7;return read(value);", "")]
    public void Different_modes_nominal_targets_and_calls_are_rejected(string body, string types)
    {
        var source = Source(body, types: types);
        var reference = CSharpCompilation.Create("InvalidNaturalReferenceDelegate",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;var read=(ref int item)=>saved+item;return 0;")]
    [InlineData("var read=(in int item)=>item++;return 0;")]
    [InlineData("var read=(out int item)=>item;return 0;")]
    [InlineData("var work=(ref int first,ref int second)=>{first=7;second=0;};int value=0;work(ref value,ref value);return 0;")]
    [InlineData("var read=(ref int item)=>ref item;return 0;")]
    [InlineData("var read=(ref int item,int other=7)=>item+other;return 0;")]
    public void Synthesized_types_keep_safety_and_source_contract_boundaries(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Reused_synthesized_delegate_has_one_pointer_layout()
    {
        var compilation = FrontendTests.Compile(Source("var first=Read;var second=(ref int item)=>item;first=second;int value=7;return first(ref value);", "static int Read(ref int value)=>value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(ParameterMode.Ref, Assert.Single(type.Invoke.Parameters).Mode);
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}
