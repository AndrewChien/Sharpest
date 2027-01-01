using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class AnonymousMethodTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]sealed class BorrowedFromAttribute(params string[] names):System.Attribute{}}";
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;delegate int Read(int value);class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("explicit", "Read read=delegate(int item){return item;};return read(7);");
        yield return Case("static", "Func<int,int> read=static delegate(int item){return item;};return read(7);");
        yield return Case("empty", "Func<int> read=delegate(){return 7;};return read();");
        yield return Case("omitted", "Func<int,int> read=delegate{return 7;};return read(0);");
        yield return Case("omitted_ref", "Alias read=delegate{return 7;};int value=0;return read(ref value);", types: "delegate int Alias(ref int value);");
        yield return Case("omitted_in", "Alias read=delegate{return 7;};int value=0;return read(in value);", types: "delegate int Alias(in int value);");
        yield return Case("omitted_owned", "Func<Leaf,int> read=delegate{return 7;};return read(new(){Value=0});", allocations: 1);
        yield return Case("omitted_locals", "Func<int,int> read=delegate{int arg1=7;return arg1;};return read(0);");
        yield return Case("natural", "var read=delegate(int item){return item;};return read(7);");
        yield return Case("natural_void", "var work=delegate(out int item){item=7;};work(out int value);return value;");
        yield return Case("natural_ref", "var read=delegate(ref int item){item++;return item;};int value=6;return read(ref value);");
        yield return Case("natural_empty", "var read=delegate(){return 7;};return read();");
        yield return Case("generic_argument", "var read=Keep(delegate(int item){return item;});return read(7);", "static T Keep<T>(T value)=>value;");
        yield return Case("generic_input", "return Apply(delegate(int item){return item+7;});", "static int Apply<T>(Func<T,int> read)where T:unmanaged=>read(default(T));");
        yield return Case("generic_output", "return Create(delegate{return 7;});", "static T Create<T>(Func<T> read)=>read();");
        yield return Case("generic_body", "return Forward(7);", "static T Forward<T>(T value){var read=delegate(T item){return item;};return read(value);}");
        yield return Case("callback_chain", "return Compose(delegate{return 7;},delegate(int item){return item;});", "static U Compose<T,U>(Func<T> first,Func<T,U> second)=>second(first());");
        yield return Case("overload", "return Pick(delegate(int item){return item;});", "static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("omitted_contexts", "return Pick(delegate{return 7;});", "static int Pick(Func<int,int> read)=>read(0);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("omitted_out_candidate", "return Pick(delegate{return 7;});", "static int Pick(Func<int> read)=>read();static int Pick(Output read)=>0;", "delegate int Output(out int value);");
        yield return Case("constructor", "Reader value=new(delegate(int item){return item;});return value.Value;", types: "struct Reader{public int Value;public Reader(Read read){Value=read(7);}}");
        yield return Case("tuple", "return Use((delegate(int item){return item;},7));", "static int Use((Read,int) pair)=>pair.Item1(pair.Item2);");
        yield return Case("conditional", "bool flag=true;Read read=flag?delegate(int item){return item;}:delegate(int item){return item+1;};return read(7);");
        yield return Case("switch", "int key=0;Read read=key switch{0=>delegate(int item){return item;},_=>delegate(int item){return item+1;}};return read(7);");
        yield return Case("owned_input", "Func<Leaf,int> read=delegate(Leaf item){return item.Value;};return read(new(){Value=7});", allocations: 1);
        yield return Case("owned_result", "Func<Leaf> read=delegate{return new Leaf(){Value=7};};return read().Value;", allocations: 1);
        yield return Case("view", "View read=delegate(ReadOnlySpan<int> items){return items[0];};int[] values=[7];return read(values);", types: "delegate int View(ReadOnlySpan<int> items);", allocations: 1);
        yield return Case("ref_result", "Alias read=delegate(ref int item){return ref item;};int value=7;ref int alias=ref read(ref value);return alias;", types: "[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref int Alias(ref int value);");
        yield return Case("nested", "Func<int,Func<int,int>> factory=delegate(int ignored){return delegate(int item){return item;};};return factory(0)(7);");
        yield return Case("local_constant", "const int Magic=7;Func<int> read=delegate{return Magic;};return read();");
        yield return Case("same_type", "var first=(int item)=>item;var second=delegate(int item){return item;};first=second;return first(7);");
        yield return Case("lambda_constant", "const int Magic=7;Func<int> read=()=>Magic;return read();");
        yield return Case("natural_constant", "const int Magic=7;var read=delegate(){return Magic;};return read();");
        yield return Case("input_output", "return Apply(0,delegate{return 7;});", "static T Apply<T>(T value,Func<T,T> read)where T:unmanaged=>read(value);");
        yield return Case("different_arities", "return Pick(delegate{return 7;});", "static int Pick(Func<int> read)=>read();static int Pick(Func<int,int,bool> read)=>0;");
        yield return Case("borrowed_result", "View read=delegate(ReadOnlySpan<int> items){return items;};int[] values=[7];return read(values)[0];", types: "[return:Sharpest.CompilerServices.BorrowedFrom(\"values\")]delegate ReadOnlySpan<int> View(ReadOnlySpan<int> values);", allocations: 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Anonymous_methods_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Output read=delegate{return 7;};return 0;", "delegate int Output(out int value);")]
    [InlineData("Read read=delegate(int item,int other){return item;};return 0;", "")]
    [InlineData("Read read=delegate(ref int item){return item;};return 0;", "")]
    [InlineData("Read read=delegate(int item){return true;};return 0;", "")]
    [InlineData("Read read=delegate(int item){};return 0;", "")]
    [InlineData("var read=delegate{return 7;};return 0;", "")]
    [InlineData("Read read=delegate(int item=7){return item;};return 0;", "")]
    [InlineData("var read=delegate(params int[] items){return 7;};return 0;", "")]
    [InlineData("static T Apply<T>(Func<T,T> read)where T:unmanaged=>read(default(T));return Apply(delegate{return 7;});", "")]
    public void Invalid_anonymous_signatures_and_results_are_rejected(string body, string types)
    {
        var source = Source(body, types: types);
        var reference = CSharpCompilation.Create("InvalidAnonymousMethod",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int local=7;Func<int> read=delegate{return local;};return 0;", "SHP3058")]
    [InlineData("int local=7;Func<int> read=static delegate{return local;};return 0;", "SHP3058")]
    [InlineData("Alias read=delegate(in int item){item=7;return item;};return 0;", "SHP3006")]
    [InlineData("Output read=delegate(out int item){return item;};return 0;", "SHP2001")]
    [InlineData("var work=delegate(ref int first,ref int second){first=7;second=0;};int value=0;work(ref value,ref value);return 0;", "OWN2002")]
    [InlineData("var read=delegate(Leaf item){return item.Value;};Leaf leaf=new(){Value=7};read(leaf);return leaf.Value;", "OWN2001")]
    [InlineData("Read read=delegate(int item){int item=7;return item;};return 0;", "SHP1003")]
    public void Anonymous_methods_keep_safety_checks(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, types: "delegate int Alias(in int value);delegate int Output(out int value);"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Anonymous_method_and_lambda_share_one_pointer_type()
    {
        var compilation = FrontendTests.Compile(Source("var first=(int item)=>item;var second=delegate(int item){return item;};first=second;return first(7);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}
