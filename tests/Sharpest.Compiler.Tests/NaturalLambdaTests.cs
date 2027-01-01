using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NaturalLambdaTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("parameterless", "var read=()=>7;return read();");
        yield return Case("explicit_input", "var read=(int value)=>value+1;return read(6);");
        yield return Case("static", "var read=static (int value)=>value;return read(7);");
        yield return Case("explicit_result", "var read=int () =>7;return read();");
        yield return Case("byte_result", "var read=byte () =>7;return read();");
        yield return Case("contextual_new", "var read=Leaf () =>new(){Value=7};return read().Value;", allocations: 1);
        yield return Case("block", "var read=(int value)=>{int next=value+1;return next;};return read(6);");
        yield return Case("block_common", "var read=(bool flag)=>{if(flag)return (byte)7;return 0;};return Use(read(true));", "static int Use(int value)=>value;static int Use(byte value)=>0;");
        yield return Case("action_expression", "var work=()=>Touch();work();return 7;", "static void Touch(){}");
        yield return Case("action_block", "var work=()=>{};work();return 7;");
        yield return Case("action_return", "var work=(bool flag)=>{if(flag)return;};work(true);return 7;");
        yield return Case("explicit_void", "var work=void () =>{};work();return 7;");
        yield return Case("multiple_inputs", "var read=(int first,int second)=>first+second;return read(3,4);");
        yield return Case("copy", "var read=(int value)=>value;var copy=read;return copy(7);");
        yield return Case("reuse_builtin", "var read=(int value)=>value;Func<int,int> other=read;return other(7);");
        yield return Case("generic_value", "var read=(int value)=>value;return Apply(read,7);", "static T Apply<T>(Func<T,T> read,T value)=>read(value);");
        yield return Case("generic_body_frozen", "return Forward(7);", "static int Read<T>(T value)=>7;static int Read(int value)=>0;static int Forward<T>(T value){var read=(T item)=>Read(item);return read(value);}");
        yield return Case("output_local", "var read=()=>Read(out int value)+value;return read();", "static int Read(out int value){value=4;return 3;}");
        yield return Case("owned_return", "var create=()=>new Leaf{Value=7};return create().Value;", allocations: 1);
        yield return Case("owned_input", "var read=(Leaf value)=>value.Value;return read(new Leaf{Value=7});", allocations: 1);
        yield return Case("tuple_result", "var read=()=>(3,4);var value=read();return value.Item1+value.Item2;");
        yield return Case("tuple_element", "var read=(int value)=>value;var pair=(read,7);return pair.Item1(pair.Item2);");
        yield return Case("conditional_expression", "var read=(bool flag)=>flag?7:0;return read(true);");
        yield return Case("switch_result", "var read=(int key)=>key switch{0=>7,_=>0};return read(0);");
        yield return Case("parenthesized_initializer", "var read=((int value)=>value+1);return read(6);");
        yield return Case("nullable_result", "var read=int? () =>null;return read().HasValue?0:7;");
        yield return Case("result_conversion", "var read=int () =>(byte)7;return Use(read());", "static int Use(int value)=>value;static int Use(byte value)=>0;");
        yield return Case("nested_explicit_result", "var create=Func<int> () =>()=>7;return create()();");
        yield return Case("generic_identity", "return First(0)+Second(true);", "static int First<T>(T value){var read=(T item)=>7;return read(value);}static int Second<T>(T value){var read=(T item)=>0;return read(value);}");
        yield return Case("loop_initializer", "for(var read=(int value)=>value;;){return read(7);}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_func_and_action_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "parameterless" or "explicit_input" or "owned_return")
            Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("var read=value=>value;return 0;")]
    [InlineData("var read=()=>null;return 0;")]
    [InlineData("var read=()=>default;return 0;")]
    [InlineData("var read=()=>new();return 0;")]
    [InlineData("var read=(bool flag)=>{if(flag)return 7;return false;};return 0;")]
    [InlineData("var read=(bool flag)=>{if(flag)return 7;};return 0;")]
    [InlineData("var read=int () =>false;return 0;")]
    [InlineData("var pair=((int value)=>value,7);return 0;")]
    [InlineData("return ((int value)=>value+1)(6);")]
    public void Incomplete_or_invalid_signatures_are_rejected(string body)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidNaturalLambda",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;var read=()=>saved;return 0;", "SHP3058")]
    [InlineData("var read=()=>{int saved;return saved;};return 0;", "SHP2001")]
    [InlineData("var read=(Leaf value)=>{Leaf moved=value;return value.Value;};return 0;", "OWN2001")]
    [InlineData("var read=(ref int value)=>ref value;return 0;", "SHP3058")]
    [InlineData("var read=(params int[] values)=>values.Length;return 0;", "SHP3058")]
    [InlineData("var read=(ReadOnlySpan<int> values)=>values;return 0;", "SHP3058")]
    [InlineData("var read=(int value,int value)=>value;return 0;", "SHP1003")]
    [InlineData("int value=7;var read=(int value)=>value;return 0;", "SHP1003")]
    public void Natural_types_keep_safety_and_representation_boundaries(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Inferred_delegate_uses_the_existing_one_pointer_layout()
    {
        var compilation = FrontendTests.Compile(Source("var read=(int value)=>value;return read(7);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal("System.Func<int,int>", type.FullName);
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_natural_lambda_returns_owned_value(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
