using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NaturalFunctionArgumentTests
{
    private const string Keep = "static T Keep<T>(T value)=>value;";
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = Keep, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("parameterless", "return Keep(()=>7)();");
        yield return Case("explicit_input", "var read=Keep((int value)=>value+1);return read(6);");
        yield return Case("static", "return Keep(static ()=>7)();");
        yield return Case("block", "return Keep(()=>{int value=7;return value;})();");
        yield return Case("explicit_result", "return Keep(byte () =>7)();");
        yield return Case("action", "var work=Keep(static ()=>{});work();return 7;");
        yield return Case("method_group", "return Keep(Seven)();", Keep+"static int Seven()=>7;");
        yield return Case("generic_group", "return Keep(Same<int>)(7);", Keep+"static T Same<T>(T value)=>value;");
        yield return Case("qualified_group", "return Keep(Api.Seven)();", Keep, "static class Api{public static int Seven()=>7;}");
        yield return Case("tuple_element", "return First((()=>7,0))();", "static T First<T>((T,int) pair)=>pair.Item1;");
        yield return Case("nested_tuple", "return First(((0,(int value)=>value),true))(7);", "static T First<T>(((int,T),bool) pair)=>pair.Item1.Item2;");
        yield return Case("generic_local", "static T Local<T>(T value)=>value;return Local(()=>7)();", "");
        yield return Case("instance", "Reader reader=new();return reader.Keep(()=>7)();", "", "struct Reader{public T Keep<T>(T value)=>value;}");
        yield return Case("extension", "return 0.Keep(()=>7)();", "", "static class Extensions{public static T Keep<T>(this int self,T value)=>value;}");
        yield return Case("generic_owner", "return Reader<bool>.Keep(()=>7)();", "", "struct Reader<S>{public static T Keep<T>(T value)=>value;}");
        yield return Case("known_builtin", "Func<int> other=()=>0;return First(()=>7,other)();", "static T First<T>(T value,T other)=>value;");
        yield return Case("known_user_delegate", "Read other=()=>0;return First(()=>7,other)();", "static T First<T>(T value,T other)=>value;", "delegate int Read();");
        yield return Case("overload_tags", "return Pick(()=>7,0);", "static int Pick<T>(T read,int tag)=>7;static int Pick<T>(T read,byte tag)=>0;");
        yield return Case("shaped_overload", "return Pick(()=>7);", "static int Pick<T>(T read)=>0;static int Pick<T>(Func<T> read){read();return 7;}");
        yield return Case("contextual_new_fallback", "return Pick(()=>new(){Value=7}).Value;", "static int Pick<T>(T read)=>0;static Leaf Pick(Func<Leaf> read)=>read();", allocations: 1);
        yield return Case("generic_group_fallback", "return Pick(Same);", "static T Same<T>(T value)=>value;static int Pick<T>(T read)=>0;static int Pick(Func<int,int> read)=>read(7);");
        yield return Case("overloaded_group_fallback", "return Pick(Read);", "static int Read(int value)=>value;static bool Read(bool value)=>value;static int Pick<T>(T read)=>0;static int Pick(Func<int,int> read)=>read(7);");
        yield return Case("generic_body_frozen", "return Forward(7);", Keep+"static int Read<T>(T value)=>7;static int Read(int value)=>0;static int Forward<T>(T value){var read=Keep((T item)=>Read(item));return read(value);}");
        yield return Case("owned_return", "return Keep(()=>new Leaf{Value=7})().Value;", allocations: 1);
        yield return Case("owned_input", "var read=Keep((Leaf value)=>value.Value);return read(new Leaf{Value=7});", allocations: 1);
        yield return Case("static_constraint", "return Forward<Number>();", Keep+"static int Forward<T>()where T:INumber<T> =>Keep(T.Read)();", "interface INumber<T>where T:INumber<T>{static abstract int Read();}struct Number:INumber<Number>{public static int Read()=>7;}");
        yield return Case("named", "return Keep(value:()=>7)();");
        yield return Case("callback_chain", "return Apply(()=>7,read=>read());", "static U Apply<T,U>(T first,Func<T,U> second)=>second(first);");
        yield return Case("reverse_callback_chain", "return Apply(read=>read(),()=>7);", "static U Apply<T,U>(Func<T,U> second,T first)=>second(first);");
        yield return Case("mixed_sources", "return First(()=>7,Seven)();", "static T First<T>(T first,T second)=>first;static int Seven()=>0;");
        yield return Case("output_local", "return Keep(()=>Read(out int value)+value)();", Keep+"static int Read(out int value){value=4;return 3;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_function_arguments_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "parameterless" or "overload_tags" or "shaped_overload")
            Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Keep(value=>value)(7);", "")]
    [InlineData("var read=Keep(()=>null);return 0;", "")]
    [InlineData("var read=Keep(()=>new());return 0;", "")]
    [InlineData("var read=Keep(()=>default);return 0;", "")]
    [InlineData("var read=Keep(Same);return 0;", "static T Same<T>(T value)=>value;")]
    [InlineData("var read=Keep(Read);return 0;", "static int Read(int value)=>value;static bool Read(bool value)=>value;")]
    [InlineData("var read=First((int value)=>value,(bool value)=>value);return 0;", "static T First<T>(T first,T second)=>first;")]
    public void Missing_or_incompatible_natural_types_are_rejected(string body, string methods)
    {
        var source = Source(body, Keep+methods);
        var reference = CSharpCompilation.Create("InvalidNaturalFunctionArgument",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;var read=Keep(()=>saved);return 0;", "SHP3058")]
    [InlineData("var read=Keep((Leaf value)=>{Leaf moved=value;return value.Value;});return 0;", "OWN2001")]
    [InlineData("var read=Keep((ref int value)=>ref value);return 0;", "SHP3038")]
    public void Natural_inference_keeps_safety_and_representation_boundaries(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, Keep));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Inferred_type_is_the_existing_func_pointer()
    {
        var compilation = FrontendTests.Compile(Source("var read=Keep((int value)=>value);Func<int,int> copy=read;return copy(7);", Keep));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal("System.Func<int,int>", type.FullName);
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}
