using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NameOfTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types +
        "struct Info{public int Value;public Info Next=>default;}class Item{public int Value;public Info Next=>default;public static int Read(int value)=>value;private int Hidden;}" +
        "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string body, string members = "", string types = "", int allocations = 0) =>
        [name, Source(body, members, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("local", "int value=7;return nameof(value)==\"value\"?value:0;");
        yield return Case("unassigned", "int value;return nameof(value)==\"value\"?7:0;");
        yield return Case("escaped", "int @return=0;return nameof(@return)==\"return\"?7:0;");
        yield return Case("unicode", "int 数值=0;return nameof(数值)==\"数值\"?7:0;");
        yield return Case("parameter", "return Label(7)==\"value\"?7:0;", "static string Label(int value)=>nameof(value);");
        yield return Case("out_parameter", "string name=Label(out int value);return name==\"value\"?value:0;", "static string Label(out int value){string name=nameof(value);value=7;return name;}");
        yield return Case("local_function", "static int Read()=>7;return nameof(Read)==\"Read\"?Read():0;");
        yield return Case("method_group", "return nameof(Item.Read)==\"Read\"?7:0;");
        yield return Case("unqualified_group", "return nameof(Read)==\"Read\"?Read(7):0;", "static int Read(int value)=>value;static bool Read(bool value)=>value;");
        yield return Case("type", "return nameof(Item)==\"Item\"?7:0;");
        yield return Case("static_type", "return nameof(Program)==\"Program\"?7:0;");
        yield return Case("qualified_type", "return nameof(Names.Label)==\"Label\"?7:0;", types: "namespace Names{struct Label{public int Value;}}");
        yield return Case("global_member", "return nameof(global::Item.Value)==\"Value\"?7:0;");
        yield return Case("namespace", "return nameof(Names.Deep)==\"Deep\"?7:0;", types: "namespace Names.Deep{}");
        yield return Case("system_namespace", "return nameof(System.Collections.Generic)==\"Generic\"?7:0;");
        yield return Case("generic_type", "return nameof(Box<int>)==\"Box\"?7:0;", types: "struct Box<T>{public T Value;}");
        yield return Case("builtin_generic", "return nameof(List<int>)==\"List\"?7:0;");
        yield return Case("qualified_builtin_generic", "return nameof(System.Collections.Generic.List<int>)==\"List\"?7:0;");
        yield return Case("generic_parameter", "return Label(7)==\"T\"?7:0;", "static string Label<T>(T value)=>nameof(T);");
        yield return Case("field", "return nameof(Item.Value)==\"Value\"?7:0;");
        yield return Case("property", "return nameof(Item.Next)==\"Next\"?7:0;");
        yield return Case("property_chain", "return nameof(Item.Next.Next.Value)==\"Value\"?7:0;");
        yield return Case("instance", "Item item=new(){Value=7};return nameof(item.Value)==\"Value\"?item.Value:0;", allocations: 1);
        yield return Case("unassigned_receiver", "Item item;return nameof(item.Next.Value)==\"Value\"?7:0;");
        yield return Case("moved", "Item item=new(){Value=7};Item other=item;return nameof(item.Value)==\"Value\"?other.Value:0;", allocations: 1);
        yield return Case("local_self", "const string Self=nameof(Self);return Self==\"Self\"?7:0;");
        yield return Case("member_self", "return Self==\"Self\"?7:0;", "const string Self=nameof(Self);");
        yield return Case("forward", "return Label==\"Value\"?7:0;", "const string Label=nameof(Item.Value);");
        yield return Case("constant_cycle_names", "return First==\"Second\"&&Second==\"First\"?7:0;", "const string First=nameof(Second),Second=nameof(First);");
        yield return Case("constant_composition", "int value;const string Label=$\"<{nameof(value)}>\";return Label==\"<value>\"?7:0;");
        yield return Case("default", "return Label()==\"Item\"?7:0;", "static string Label(string text=nameof(Item))=>text;");
        yield return Case("constructor_default", "Holder value=new();return value.Text==\"Item\"?7:0;", types: "class Holder{public string Text;public Holder(string text=nameof(Item)){Text=text;}}", allocations: 1);
        yield return Case("record_default", "Label value=new(0);return value.Text==\"Item\"?7:0;", types: "readonly record struct Label(int Anchor,string Text=nameof(Item));");
        yield return Case("member_initializer", "Holder value=new();return value.Text==\"Item\"?7:0;", types: "class Holder{public string Text=nameof(Item);}", allocations: 1);
        yield return Case("switch_pattern", "int value=0;string text=\"value\";return text switch{nameof(value)=>7,_=>0};");
        yield return Case("enum", "return nameof(Kind.Ready)==\"Ready\"&&nameof(Kind)==\"Kind\"?7:0;", types: "enum Kind{Ready}");
        yield return Case("delegate", "return nameof(Read)==\"Read\"?7:0;", types: "delegate int Read(int value);");
        yield return Case("captureless_name", "int value=7;Func<string> label=static()=>nameof(value);return label()==\"value\"?value:0;");
        yield return Case("anonymous_name", "int value=7;Func<string> label=delegate{return nameof(value);};return label()==\"value\"?value:0;");
        yield return Case("private_in_owner", "return Label()==\"Hidden\"?7:0;", "static int Hidden(int value)=>value;static string Label()=>nameof(Hidden);");
        yield return Case("instance_name", "Named value=new(){Value=7};return value.Label()==\"Value\"?value.Value:0;", types: "class Named{public int Value;public string Label()=>nameof(this.Value);}", allocations: 1);
        yield return Case("shadow_method", "int value=7;return nameof(value)==\"call\"?7:0;", "static string nameof(int value)=>\"call\";");
        yield return Case("escaped_call", "int value=7;return @nameof(value)==\"call\"?7:0;", "static string nameof(int value)=>\"call\";");
        yield return Case("shadow_delegate", "int value=7;Func<int,string> nameof=static(int item)=>\"call\";return nameof(value)==\"call\"?7:0;");
        yield return Case("overload_access", "return nameof(Mixed.Read)==\"Read\"?7:0;", types: "static class Mixed{static bool Read(bool value)=>value;public static int Read(int value)=>value;}");
        yield return Case("generic_field_chain", "return nameof(Box<Item>.Value.Next.Value)==\"Value\"?7:0;", types: "struct Box<T>{public T Value;}");
        yield return Case("getter_not_called", "return nameof(Trap.Next.Value)==\"Value\"?7:0;", types: "class Trap{public Item Next=>new(){Value=7};}");
        yield return Case("field_name_in_lambda", "Named value=new(){Value=7};return value.Label()==\"Value\"?value.Value:0;", types: "class Named{public int Value;public string Label(){Func<string> label=static()=>nameof(Value);return label();}}", allocations: 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Names_match_csharp_without_evaluating_the_operand(string name, string source, int allocations)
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
    [InlineData("nameof(Missing)")]
    [InlineData("nameof(Item.Missing)")]
    [InlineData("nameof(Item.Hidden)")]
    [InlineData("nameof((value))")]
    [InlineData("nameof(value+1)")]
    [InlineData("nameof(Item.Read(value))")]
    [InlineData("nameof(new Item().Value)")]
    [InlineData("nameof(items[0].Value)")]
    [InlineData("nameof(Item.Read<int>)")]
    [InlineData("nameof()")]
    [InlineData("nameof(value,value)")]
    [InlineData("nameof(name:value)")]
    [InlineData("nameof(ref value)")]
    [InlineData("nameof(this.Value)")]
    [InlineData("@nameof(value)")]
    [InlineData("nameof(global::Item)")]
    public void Invalid_operands_are_rejected_by_both_compilers(string expression)
    {
        var source = Source("int value=0;Item[] items=[];string label=" + expression + ";return 0;");
        var reference = CSharpCompilation.Create("InvalidNameOf",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void NameOf_and_string_literal_emit_identical_llvm()
    {
        const string prefix = "struct Item{public int Value;}static class Program{static int Main()=>Label().ByteLength;static string Label()=>";
        var named = FrontendTests.Compile(prefix + "nameof(Item.Value);}");
        var literal = FrontendTests.Compile(prefix + "\"Value\";}");
        Assert.True(named.Success, string.Join("\n", named.Diagnostics));
        Assert.True(literal.Success, string.Join("\n", literal.Diagnostics));
        Assert.Equal(literal.EmitLlvm(), named.EmitLlvm());
    }

    [Fact]
    public void NameOf_alone_enables_the_existing_text_runtime()
    {
        var compilation = FrontendTests.Compile("struct Item{public int Value;}static class Program{static int Main()=>nameof(Item.Value).ByteLength;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(5, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Fact]
    public void Naming_a_moved_owner_does_not_restore_it()
    {
        var compilation = FrontendTests.Compile(Source("Item item=new(){Value=7};Item other=item;string label=nameof(item);return item.Value;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "OWN2001");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void A_shadowing_method_does_not_fall_back_to_the_operator()
    {
        var source = Source("int value=0;string label=nameof(value);return 0;", "static string nameof(string value)=>value;");
        var reference = CSharpCompilation.Create("ShadowedNameOf",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void External_metadata_members_remain_an_explicit_boundary()
    {
        var source = Source("return nameof(string.Length)==\"Length\"?7:0;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1002");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
