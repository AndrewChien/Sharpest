using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NaturalMethodGroupTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("parameterless", "var read=Seven;return read();", "static int Seven()=>7;");
        yield return Case("input", "var read=Same;return read(7);", "static int Same(int value)=>value;");
        yield return Case("action", "var work=Touch;work();return 7;", "static void Touch(){}");
        yield return Case("action_input", "var work=Touch;work(7);return 7;", "static void Touch(int value){}");
        yield return Case("qualified", "var read=Api.Read;return read();", types: "static class Api{public static int Read()=>7;}");
        yield return Case("namespace", "var read=Tools.Api.Read;return read();", types: "namespace Tools{static class Api{public static int Read()=>7;}}");
        yield return Case("parenthesized", "var read=(Seven);return read();", "static int Seven()=>7;");
        yield return Case("local_forward", "var read=Seven;return read();static int Seven()=>7;");
        yield return Case("local_shadow", "static int Seven()=>7;var read=Seven;return read();", "static bool Seven()=>false;");
        yield return Case("generic_explicit", "var read=Same<int>;return read(7);", "static T Same<T>(T value)=>value;");
        yield return Case("generic_factory", "var read=Seven<int>;return read();", "static int Seven<T>()=>7;");
        yield return Case("generic_local", "static T Same<T>(T value)=>value;var read=Same<int>;return read(7);");
        yield return Case("generic_owner", "var read=Api<int>.Same;return read(7);", types: "struct Api<T>{public static T Same(T value)=>value;}");
        yield return Case("generic_owner_method", "var read=Api<bool>.Same<int>;return read(7);", types: "struct Api<T>{public static U Same<U>(U value)=>value;}");
        yield return Case("explicit_arity", "var read=Read<int>;return read();", "static int Read<T>()=>7;static int Read<T,U>()=>0;");
        yield return Case("inaccessible_overload", "var read=Api.Read;return read(7);", types: "static class Api{public static int Read(int value)=>value;private static bool Read(bool value)=>value;}");
        yield return Case("scalar_shadow", "int Read=7;var value=Read;return value;", "static bool Read()=>false;");
        yield return Case("generic_body", "return Forward(7);", "static T Same<T>(T value)=>value;static int Forward<T>(T value){var read=Same<T>;read(value);return 7;}");
        yield return Case("generic_identity", "return First(0)+Second(true);", "static int Read<T>(T value)=>7;static int First<T>(T value){var read=Read<T>;return read(value);}static int Second<T>(T value){var read=Read<T>;return read(value)-7;}");
        yield return Case("owned_input", "var read=Read;return read(new Leaf{Value=7});", "static int Read(Leaf value)=>value.Value;", allocations: 1);
        yield return Case("owned_return", "var read=Make;return read().Value;", "static Leaf Make()=>new(){Value=7};", allocations: 1);
        yield return Case("tuple_result", "var read=Pair;var pair=read();return pair.Item1+pair.Item2;", "static (int,int) Pair()=>(3,4);");
        yield return Case("copy_builtin", "var read=Same;Func<int,int> other=read;var copy=other;return copy(7);", "static int Same(int value)=>value;");
        yield return Case("generic_value", "var read=Same;return Apply(read,7);", "static int Same(int value)=>value;static T Apply<T>(Func<T,T> read,T value)=>read(value);");
        yield return Case("variable_shadow", "Func<int> Seven=()=>7;var read=Seven;return read();", "static bool Seven()=>false;");
        yield return Case("property_value", "var read=Api.Callback;return read();", types: "static class Api{public static Func<int> Callback=>Seven;static int Seven()=>7;}");
        yield return Case("scalar_property", "var value=Api.Value;return value;", types: "static class Api{public static int Value=>7;}");
        yield return Case("static_constraint", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T>{var read=T.Read;return read();}", "interface INumber<T>where T:INumber<T>{static abstract int Read();}struct Number:INumber<Number>{public static int Read()=>7;}");
        yield return Case("generic_static_constraint", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T>{var read=T.Same<int>;return read(7);}", "interface INumber<T>where T:INumber<T>{static abstract U Same<U>(U value);}struct Number:INumber<Number>{public static U Same<U>(U value)=>value;public static int Same(int value)=>0;}");
        yield return Case("loop_initializer", "for(var read=Seven;;){return read();}", "static int Seven()=>7;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_method_groups_match_csharp(string name, string source, int allocations)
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
    [InlineData("var read=Same;return 0;", "static T Same<T>(T value)=>value;")]
    [InlineData("var read=Read;return 0;", "static int Read(int value)=>7;static int Read(bool value)=>0;")]
    [InlineData("var read=Read;return 0;", "static int Read()=>7;static int Read<T>(T value)=>0;")]
    [InlineData("var read=Read<int>;return 0;", "static T Read<T>(T value)=>value;static bool Read<T>(int value)=>false;")]
    [InlineData("var read=Read<int>;return 0;", "static int Read<T>(T value)=>0;static int Read<T>(int value)=>7;")]
    [InlineData("var read=Read;return 0;", "static int Read()=>7;static int Read<T>()=>0;")]
    [InlineData("var read=Read<int,bool>;return 0;", "static int Read<T>(T value)=>7;")]
    [InlineData("var read=Read<int>;return 0;", "static int Read()=>7;")]
    [InlineData("var read=Read<string>;return 0;", "static T Read<T>(T value)where T:struct =>value;")]
    public void Missing_or_inconsistent_signatures_are_rejected(string body, string methods)
    {
        var source = Source(body, methods);
        var reference = CSharpCompilation.Create("InvalidNaturalMethodGroup",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("var read=Read;return 0;", "static int Read(int value=Other())=>value;static int Other()=>7;", "", "SHP3032")]
    [InlineData("var read=Read;return 0;", "static int Read(in ReadOnlySpan<int> value)=>value.Length;", "", "SHP3013")]
    [InlineData("var read=Read;return 0;", "static ref int Read(ref int value)=>ref value;", "", "SHP3058")]
    [InlineData("var read=Read;return 0;", "static ReadOnlySpan<int> Read(ReadOnlySpan<int> values)=>values;", "", "SHP3058")]
    [InlineData("var read=Api.Read;return 0;", "", "static class Api{private static int Read()=>7;}", "SHP3058")]
    [InlineData("Reader reader=new();var read=reader.Read;return 0;", "", "struct Reader{public int Read()=>7;}", null)]
    [InlineData("var read=Read;Leaf leaf=new(){Value=7};int value=read(leaf);return leaf.Value;", "static int Read(Leaf value)=>value.Value;", "", "OWN2001")]
    [InlineData("int value=7;static int Read()=>value;var read=Read;return 0;", "", "", "SHP3058")]
    public void Natural_method_groups_keep_safety_boundaries(string body, string methods, string types, string? code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        if (code is not null) Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Natural_method_groups_reuse_builtin_pointer_layout()
    {
        var compilation = FrontendTests.Compile(Source("var read=Same;var second=(int value)=>value;Func<int,int> copy=read;return copy(second(7));", "static int Same(int value)=>value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal("System.Func<int,int>", type.FullName);
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned_return" or "generic_body")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_natural_method_groups_keep_selection_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
