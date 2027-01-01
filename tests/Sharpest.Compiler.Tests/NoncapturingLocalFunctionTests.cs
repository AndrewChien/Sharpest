using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NoncapturingLocalFunctionTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string body, string members = "", string types = "", int allocations = 0) =>
        [name, Source(body, members, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("plain", "int Read()=>7;return Read();");
        yield return Case("forward", "return Read();int Read(){return 7;}");
        yield return Case("recursive", "int Read(int count)=>count==0?7:Read(count-1);return Read(3);");
        yield return Case("mutual", "bool Even(int value)=>value==0||Odd(value-1);bool Odd(int value)=>value!=0&&Even(value-1);return Even(8)?7:0;");
        yield return Case("nested", "int Outer(int value){int Inner(int item)=>item;return Inner(value);}return Outer(7);");
        yield return Case("inside_static", "static int Outer(){int Read()=>7;return Read();}return Outer();");
        yield return Case("mixed", "int Forward()=>Read();static int Read()=>7;return Forward();");
        yield return Case("constant", "const int Magic=7;int Read()=>Magic;return Read();");
        yield return Case("static_constant", "const int Magic=7;static int Read()=>Magic;return Read();");
        yield return Case("string_constant", "const string Text=\"seven\";string Read()=>Text;return Read()==Text?7:0;");
        yield return Case("nested_constant", "int Outer(){const int Magic=7;int Read()=>Magic;return Read();}return Outer();");
        yield return Case("constant_chain", "const int Magic=7;int Outer(){int Inner()=>Magic;return Inner();}return Outer();");
        yield return Case("constant_in_lambda", "const int Magic=7;int Read(){Func<int> read=static()=>Magic;return read();}return Read();");
        yield return Case("call_before_constant", "return Read();const int Magic=7;int Read()=>Magic;");
        yield return Case("optional", "int Read(int value=7)=>value;return Read();");
        yield return Case("constant_default", "const int Magic=7;int Read(int value=Magic)=>value;return Read();");
        yield return Case("delegate", "int Read(int value)=>value;Func<int,int> read=Read;return read(7);");
        yield return Case("natural_group", "int Read()=>7;var read=Read;return read();");
        yield return Case("escaping", "return Make()();", "static Func<int> Make(){int Read()=>7;return Read;}");
        yield return Case("lambda_call", "int Read()=>7;Func<int> read=()=>Read();return read();");
        yield return Case("anonymous_call", "int Read()=>7;Func<int> read=delegate{return Read();};return read();");
        yield return Case("static_lambda_inner", "Func<int> read=static()=>{int Read()=>7;return Read();};return read();");
        yield return Case("static_parent_inner_lambda", "static int Outer(){int Read()=>7;Func<int> read=()=>Read();return read();}return Outer();");
        yield return Case("static_parent_recursive", "static int Outer(){int Read(int count)=>count==0?7:Read(count-1);return Read(1);}return Outer();");
        yield return Case("owned", "Leaf Read(Leaf value)=>value;return Read(new(){Value=7}).Value;", allocations: 1);
        yield return Case("out", "void Create(out Leaf value){value=new(){Value=7};}Create(out Leaf item);return item.Value;", allocations: 1);
        yield return Case("ref_return", "ref int Alias(ref int value)=>ref value;int item=7;ref int alias=ref Alias(ref item);return alias;");
        yield return Case("span_return", "ReadOnlySpan<int> Tail(ReadOnlySpan<int> values)=>values[1..];int[] values=[0,7];return Tail(values)[0];", allocations: 1);
        yield return Case("replacement", "void Reset(ref Leaf value){value=new(){Value=7};}Leaf item=new(){Value=0};Reset(ref item);return item.Value;", allocations: 2);
        yield return Case("generic", "T Read<T>(T value)=>value;return Read(7);");
        yield return Case("generic_constant", "const int Magic=7;T Read<T>(T value){int ignored=Magic;return value;}return Read(7);");
        yield return Case("outer_generic", "return Outer(7);", "static T Outer<T>(T value){T Read<U>(T item,U ignored)=>item;return Read(value,false);}");
        yield return Case("outer_generic_owned", "return Outer(new Leaf{Value=7}).Value;", "static T Outer<T>(T value){T Read<U>(T item,U ignored)=>item;return Read(value,false);}", allocations: 1);
        yield return Case("outer_generic_instances", "return Outer(3)+(int)Outer((byte)4);", "static T Outer<T>(T value){T Read<U>(T item,U ignored)=>item;return Read(value,false);}");
        yield return Case("nested_generic", "T Outer<T>(T value){U Read<U>(U item)=>item;return Read(value);}return Outer(7);");
        yield return Case("generic_owner", "return Holder<int>.Forward(7,true);", types: "static class Holder<T>{public static T Forward<U>(T value,U ignored){T Read<V>(T item,V other)=>item;return Read(value,ignored);}}");
        yield return Case("generic_factory", "T Make<T>()where T:new()=>new T();return Make<Item>().Value;", types: "struct Item{public int Value;public Item(){Value=7;}}");
        yield return Case("nameof_outer", "int item=7;string Name()=>nameof(item);return Name()==\"item\"?item:0;");
        yield return Case("static_nameof_local", "int Read()=>7;static string Name()=>nameof(Read);return Name()==\"Read\"?7:0;");
        yield return Case("explicit_receiver", "Box value=new(){Value=7};return value.Read();", types: "struct Box{public int Value;public int Read(){int Get(in Box item)=>item.Value;return Get(in this);}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Ordinary_local_functions_match_csharp_without_an_environment(string name, string source, int allocations)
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
    [InlineData("int Read()=>7;static int Forward()=>Read();return 0;")]
    [InlineData("int Read()=>7;Func<int> read=static()=>Read();return 0;")]
    [InlineData("int Read()=>7;Func<int> read=static delegate{return Read();};return 0;")]
    [InlineData("int Read()=>7;static Func<int> Forward()=>Read;return 0;")]
    [InlineData("int Read()=>7;Func<Func<int>> read=static()=>Read;return 0;")]
    [InlineData("int Read()=>7;static int Forward(){int Inner()=>Read();return Inner();}return 0;")]
    [InlineData("int Read()=>7;static int Forward(){Func<int> inner=()=>Read();return inner();}return 0;")]
    [InlineData("int Read()=>7;Func<int> read=()=>{static int Forward()=>Read();return Forward();};return 0;")]
    [InlineData("T Read<T>(T value)=>value;static int Forward()=>Read(7);return 0;")]
    [InlineData("int Read()=>Magic;const int Magic=7;return Read();")]
    [InlineData("static int Read()=>Magic;const int Magic=7;return Read();")]
    [InlineData("string Name()=>nameof(later);int later=7;return 0;")]
    [InlineData("string Name()=>nameof(Later);const int Later=7;return 0;")]
    [InlineData("int Read()=>7;int Read()=>0;return 0;")]
    [InlineData("{int Read()=>7;}return Read();")]
    public void Static_boundaries_and_declaration_order_match_csharp_rejections(string body)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidOrdinaryLocalFunction",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int item=7;int Read()=>item;return Read();", "SHP3058")]
    [InlineData("int item=7;void Change(){item++;}return 0;", "SHP3058")]
    [InlineData("Func<int> read=static()=>7;int Read()=>read();return 0;", "SHP3058")]
    [InlineData("Leaf Read(Leaf value){Leaf other=value;return value;}return 0;", "OWN2001")]
    [InlineData("int Read(out int value)=>value;return 0;", "SHP2001")]
    [InlineData("ref int Read(){int value=7;return ref value;}return 0;", "SHP3010")]
    [InlineData("T Read<T>(T value){T other=value;return value;}return 0;", "OWN2001")]
    public void Ordinary_local_functions_keep_capture_and_ownership_checks(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Value")]
    [InlineData("this.Value")]
    public void Ordinary_local_functions_do_not_capture_the_receiver(string expression)
    {
        var source = Source("return 0;", types: "struct Box{public int Value;public int Read(){int Get()=>" + expression + ";return Get();}}");
        var compilation = FrontendTests.Compile(source);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1002");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_and_explicit_static_locals_emit_identical_llvm()
    {
        var ordinary = FrontendTests.Compile(Source("int Read()=>7;Func<int> read=Read;return read();"));
        var explicitStatic = FrontendTests.Compile(Source("static int Read()=>7;Func<int> read=Read;return read();"));
        Assert.True(ordinary.Success, string.Join("\n", ordinary.Diagnostics));
        Assert.True(explicitStatic.Success, string.Join("\n", explicitStatic.Diagnostics));
        Assert.Equal(explicitStatic.EmitLlvm(), ordinary.EmitLlvm());
        var type = Assert.Single(ordinary.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}
