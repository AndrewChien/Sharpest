using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LambdaGenericInferenceTests
{
    private const string Create = "static T Create<T>(Func<T> read)=>read();";
    private const string Map = "static U Map<T,U>(Func<T,U> read,T value)=>read(value);";
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("result_only", "return Create(() =>7);", Create);
        yield return Case("explicit_result", "return Create(int () =>7);", Create);
        yield return Case("explicit_input", "return Apply((int value)=>value+7);", "static T Apply<T>(Func<T,T> read)where T:unmanaged=>read(default);");
        yield return Case("explicit_input_output", "return Apply((byte value)=>value+7);", "static U Apply<T,U>(Func<T,U> read)where T:unmanaged=>read(default);");
        yield return Case("selector", "return Map(value=>value+1,6);", Map);
        yield return Case("selector_named", "return Map(value:6,read:value=>value+1);", Map);
        yield return Case("block_result", "return Create(() =>{int value=7;return value;});", Create);
        yield return Case("block_common", "return Map(flag=>{if(flag)return (byte)7;return 0;},true);", Map);
        yield return Case("chain", "return Compose(() =>6,value=>value+1);", "static U Compose<T,U>(Func<T> first,Func<T,U> second)=>second(first());");
        yield return Case("reverse_chain", "return Compose(value=>value+1,() =>6);", "static U Compose<T,U>(Func<T,U> second,Func<T> first)=>second(first());");
        yield return Case("explicit_result_before_input", "return Compose(int (value)=>7,() =>true);", "static U Compose<T,U>(Func<T,U> second,Func<T> first)=>second(first());");
        yield return Case("user_delegate", "return Make(() =>7);", "static T Make<T>(Factory<T> read)=>read();", "delegate T Factory<T>();");
        yield return Case("instance", "Reader reader=new();return reader.Create(() =>7);", "", "struct Reader{public T Create<T>(Func<T> read)=>read();}");
        yield return Case("extension", "return 6.Map(value=>value+1);", "", "static class Extensions{public static U Map<T,U>(this T value,Func<T,U> read)=>read(value);}");
        yield return Case("local", "static T Make<T>(Func<T> read)=>read();return Make(() =>7);", "");
        yield return Case("generic_owner", "return Reader<bool>.Create(() =>7);", "", "struct Reader<S>{public static T Create<T>(Func<T> read)=>read();}");
        yield return Case("overload_other_argument", "return Pick(() =>7,0);", "static int Pick<T>(Func<T> read,int tag){read();return 7;}static int Pick<T>(Func<T> read,byte tag)=>0;");
        yield return Case("overload_result", "return Pick((int value)=>value+7);", "static T Pick<T>(Func<T,T> read)where T:unmanaged=>read(default);static int Pick<T>(Func<T,bool> read)=>0;");
        yield return Case("owned_return", "return Create(() =>new Leaf{Value=7}).Value;", Create, allocations: 1);
        yield return Case("array_result", "int[] values=Create(() =>new int[]{7});return values[0];", Create, allocations: 1);
        yield return Case("tuple_result", "var value=Create(() =>(3,4));return value.Item1+value.Item2;", Create);
        yield return Case("nested_shape", "return Read(() =>new int[]{7});", "static T Read<T>(Func<T[]> read)where T:unmanaged{T[] values=read();return values[0];}", allocations: 1);
        yield return Case("output_local", "return Create(() =>Read(out int value)+value);", Create+"static int Read(out int value){value=4;return 3;}");
        yield return Case("generic_body_frozen", "return Forward(7);", "static int Read<T>(T value)=>7;static int Read(int value)=>0;static int Forward<T>(T value)=>Map(item=>Read(item),value);"+Map);
        yield return Case("readonly_input", "return Apply((in int value)=>value+7);", "static int Apply<T>(Read<T> read)where T:unmanaged{T value=default;return read(in value);}", "delegate int Read<T>(in T value);");
        yield return Case("ref_signature", "return Apply(ref int (ref int value)=>ref value);", "static int Apply<T>(Alias<T> read)where T:unmanaged{T value=default;read(ref value);return 7;}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref T Alias<T>(ref T value);");
        yield return Case("constrained_delegate", "return Make(() =>new Leaf{Value=7}).Value;", "static T Make<T>(Factory<T> read)where T:class=>read();", "delegate T Factory<T>()where T:class;", 1);
        yield return Case("constraints_filter", "return Pick(() =>7);", "static int Pick<T>(Func<T> read)where T:unmanaged{read();return 7;}static int Pick<T>(Func<T> read,int tag=0)where T:class=>0;");
        yield return Case("numeric_bounds", "return Use(Pair(() =>(byte)7,() =>0));", "static T Pair<T>(Func<T> first,Func<T> second)=>first();static int Use(int value)=>value;static int Use(byte value)=>0;");
        yield return Case("reverse_numeric_bounds", "return Use(Pair(() =>7,() =>(byte)0));", "static T Pair<T>(Func<T> first,Func<T> second)=>first();static int Use(int value)=>value;static int Use(byte value)=>0;");
        yield return Case("repeated_nested_bound", "return Use(First(() =>((byte)7,0)));", "static T First<T>(Func<(T,T)> read)where T:unmanaged=>read().Item1;static int Use(int value)=>value;static int Use(byte value)=>0;");
        yield return Case("cycle_candidate", "return Pick(value=>value+7,0);", "static int Pick<T>(Func<T,T> read,int tag)=>0;static U Pick<U>(Func<int,U> read,byte tag)=>read(0);");
        yield return Case("tuple_callback", "return Read((() =>7,0));", "static T Read<T>((Func<T>,int) input)=>input.Item1();");
        yield return Case("argument_once", "int trace=0;int result=Map(value=>value,Next(ref trace));return result+trace;", Map+"static int Next(ref int trace){trace++;return 6;}");
        yield return Case("unselected_borrow_contract", "return Choose((ReadOnlySpan<int> first,ReadOnlySpan<int> second)=>first,0);", "static int Choose<T>(Left<T> read,int tag)where T:unmanaged{ReadOnlySpan<T> empty=ReadOnlySpan<T>.Empty;return read(empty,empty).Length+7;}static int Choose<T>(Right<T> read,byte tag)where T:unmanaged=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"first\")]delegate ReadOnlySpan<T> Left<T>(ReadOnlySpan<T> first,ReadOnlySpan<T> second);[return:Sharpest.CompilerServices.BorrowedFrom(\"second\")]delegate ReadOnlySpan<T> Right<T>(ReadOnlySpan<T> first,ReadOnlySpan<T> second);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Inferred_signatures_and_results_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "owned_return" or "overload_other_argument")
            Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Apply(value=>value);", "static int Apply<T>(Func<T,T> read)=>7;")]
    [InlineData("return Map((int value)=>value,true);", Map)]
    [InlineData("return Create(() =>{});", Create)]
    [InlineData("return Create(() =>new Leaf());", "static int Create<T>(Func<T> read)where T:unmanaged=>7;")]
    public void Missing_conflicting_and_constrained_types_are_rejected(string body, string methods)
    {
        var source = Source(body, methods);
        var reference = CSharpCompilation.Create("InvalidLambdaGenericInference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};int result=Map(item=>item.Value,value);return value.Value;", Map, "OWN2001")]
    [InlineData("int value=7;return Create(() =>value);", Create, "SHP3058")]
    [InlineData("return Create(() =>{int value;return value;});", Create, "SHP2001")]
    [InlineData("return Accept((Leaf item)=>{Leaf other=item;return item;});", "static int Accept<T,U>(Func<T,U> read)=>7;", "OWN2001")]
    public void Inference_keeps_ownership_capture_and_initialization_checks(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_inferred_callback_returns_owned_value(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
