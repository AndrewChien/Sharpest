using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NaturalOptionalDelegateTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{const int Seven=7;public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("lambda", "var read=(int item=7)=>item;return read();");
        yield return Case("explicit_result", "var read=static int (int item=7)=>item;return read.Invoke();");
        yield return Case("void", "var work=static (int item=7)=>{};work();return 7;");
        yield return Case("named", "var read=(int first=3,int second=4)=>first+second;return read(arg2:4);");
        yield return Case("ref_required", "var read=(ref int item,int increment=4)=>item+=increment;int value=3;return read(ref value);");
        yield return Case("in_optional", "var read=(in int item=7)=>item;return read();");
        yield return Case("out_required", "var work=(out int item,int fallback=7)=>{item=fallback;};work(out int value);return value;");
        yield return Case("local_constant", "const int Local=7;var read=(int item=Local)=>item;return read();");
        yield return Case("member_constant", "var read=(int item=Seven)=>item;return read();");
        yield return Case("byte", "var read=(byte item=7)=>(int)item;return read();");
        yield return Case("character", "var read=(char item='a')=>item=='a'?7:0;return read();");
        yield return Case("enumeration", "var read=(Mode item=Mode.Seven)=>(int)item;return read();", types: "enum Mode:byte{Seven=7}");
        yield return Case("nullable_null", "var read=(int? item=null)=>item??7;return read();");
        yield return Case("nullable_value", "var read=(int? item=7)=>item??0;return read();");
        yield return Case("text", "var read=(string item=\"seven\")=>item==\"seven\"?7:0;return read();");
        yield return Case("struct_default", "var read=(Pair item=default)=>item.Value+7;return read();", types: "struct Pair{public int Value;}");
        yield return Case("method", "var read=Read;return read();", "static int Read(int item=7)=>item;");
        yield return Case("method_in", "var read=Read;return read();", "static int Read(in int item=7)=>item;");
        yield return Case("generic_method", "var read=Read<int>;return read();", "static int Read<T>(T item=default(T))where T:unmanaged=>7;");
        yield return Case("local_method", "static int Read(int item=7)=>item;var read=Read;return read();");
        yield return Case("generic_argument", "var read=Keep((int item=7)=>item);return read();", "static T Keep<T>(T value)=>value;");
        yield return Case("generic_group_argument", "var read=Keep(Read);return read();", "static T Keep<T>(T value)=>value;static int Read(int item=7)=>item;");
        yield return Case("generic_body", "return Forward<int>();", "static F Keep<F>(F value)=>value;static int Forward<T>()where T:unmanaged{var read=Keep((T item=default(T))=>7);return read();}");
        yield return Case("generic_null", "return Forward<int>();", "static F Keep<F>(F value)=>value;static int Forward<T>()where T:unmanaged{var read=Keep((T? item=null)=>item.HasValue?0:7);return read();}");
        yield return Case("same_value", "var first=(int item=3+4)=>item;var second=Read;first=second;return first();", "static int Read(int item=7)=>item;");
        yield return Case("zero_default", "var first=(int item=default)=>item+7;var second=(int item=0)=>item+7;first=second;return first();");
        yield return Case("null_default", "var first=(int? item=default)=>item??7;var second=(int? item=null)=>item??7;first=second;return first();");
        yield return Case("same_text", "var first=(string item=\"seven\")=>item==\"seven\"?7:0;var second=(string item=\"se\"+\"ven\")=>item==\"seven\"?7:0;first=second;return first();");
        yield return Case("target_default", "Read read=(int item=0)=>item;return read();", types: "delegate int Read(int item=7);");
        yield return Case("target_func", "Func<int,int> read=(int item=0)=>item;return read(7);");
        yield return Case("target_lambda", "var read=(int item=7)=>item;read=(int item)=>item;return read();");
        yield return Case("owned_input", "var read=(Leaf item,int increment=3)=>item.Value+increment;return read(new(){Value=4});", allocations: 1);
        yield return Case("generic_local", "static int Read<T>(T item=default(T))where T:unmanaged=>7;var read=Read<int>;return read();");
        yield return Case("generic_owner", "return Reader<int>.Run();", types: "static class Reader<T>where T:unmanaged{public static int Run(){var read=(T item=default(T))=>7;return read();}}");
        yield return Case("static_constraint", "return Forward<Number>();", "static int Forward<T>()where T:IRead<T>{var read=T.Read;return read();}", "interface IRead<T>where T:IRead<T>{static abstract int Read(int item=7);}struct Number:IRead<Number>{public static int Read(int item=0)=>item;}");
        yield return Case("byte_identity", "var first=(byte item=7)=>(int)item;var second=Read;first=second;return first();", "static int Read(byte item=(byte)7)=>item;");
        yield return Case("named_order", "int trace=0;var read=(int first=0,int second=0)=>first*10+second;int answer=read(arg2:Next(ref trace),arg1:Next(ref trace));return answer==21&&trace==2?7:0;", "static int Next(ref int value)=>++value;");
        yield return Case("generic_default_value", "return Forward<int>()+7;", "static F Keep<F>(F value)=>value;static T Forward<T>()where T:unmanaged{var read=Keep((T item=default(T))=>item);return read();}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_defaults_match_csharp(string name, string source, int allocations)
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
    [InlineData("var first=(int item=7)=>item;var second=(int item=0)=>item;first=second;return 0;")]
    [InlineData("var first=(int item=7)=>item;var second=(int item)=>item;first=second;return 0;")]
    [InlineData("var read=(int item=7)=>item;Func<int,int> target=read;return 0;")]
    [InlineData("var read=(int item=7)=>item;Read target=read;return 0;")]
    [InlineData("Func<int,int> read=(int item=7)=>item;return read();")]
    [InlineData("var first=(int? item=null)=>item;var second=(int? item=0)=>item;first=second;return 0;")]
    [InlineData("var first=(string item=\"first\")=>item;var second=(string item=\"second\")=>item;first=second;return 0;")]
    public void Different_defaults_and_nominal_targets_are_rejected(string body)
    {
        var source = Source(body, types: "delegate int Read(int item=7);");
        var reference = CSharpCompilation.Create("InvalidNaturalOptionalDelegate",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("var read=(int item=Read())=>item;return 0;", "SHP3032")]
    [InlineData("Func<int,int> read=(int item=Read())=>item;return 0;", "SHP3032")]
    [InlineData("var read=(byte item=256)=>item;return 0;", "SHP1004")]
    [InlineData("var read=(ref int item=7)=>item;return 0;", "SHP3050")]
    [InlineData("var read=(int item=7,int required)=>item+required;return 0;", "SHP3050")]
    [InlineData("var read=(Leaf item=default)=>item.Value;return 0;", "SHP3005")]
    [InlineData("int local=7;var read=(int item=local)=>item;return 0;", "SHP3032")]
    [InlineData("int local=7;var read=(int item=7)=>local;return 0;", "SHP3058")]
    [InlineData("var read=(Leaf item,int other=7)=>item.Value;Leaf leaf=new(){Value=7};read(leaf);return leaf.Value;", "OWN2001")]
    public void Defaults_keep_declaration_and_ownership_checks(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "static int Read()=>7;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Omission_is_expanded_without_changing_pointer_layout_or_llvm()
    {
        var omitted = FrontendTests.Compile(Source("var read=(int item=7)=>item;return read();"));
        var supplied = FrontendTests.Compile(Source("var read=(int item=7)=>item;return read(7);"));
        Assert.True(omitted.Success, string.Join("\n", omitted.Diagnostics));
        Assert.True(supplied.Success, string.Join("\n", supplied.Diagnostics));
        Assert.Equal(supplied.EmitLlvm(), omitted.EmitLlvm());
        var type = Assert.Single(omitted.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}
