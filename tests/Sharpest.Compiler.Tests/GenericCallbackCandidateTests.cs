using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericCallbackCandidateTests
{
    private const string Picks = "static U Pick<U>(Func<int,U> read,int tag)=>read(0);static U Pick<U>(Func<bool,U> read,bool tag)=>read(false);";
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("scalar", "return Pick(value=>value+7,0);", Picks);
        yield return Case("reversed_arguments", "return Pick(0,value=>value+7);", "static U Pick<U>(int tag,Func<int,U> read)=>read(0);static U Pick<U>(bool tag,Func<bool,U> read)=>read(false);");
        yield return Case("named", "return Pick(tag:0,read:value=>value+7);", Picks);
        yield return Case("reversed_declarations", "return Pick(value=>value+7,0);", "static U Pick<U>(Func<bool,U> read,bool tag)=>read(false);static U Pick<U>(Func<int,U> read,int tag)=>read(0);");
        yield return Case("constant_narrowing", "return Pick(value=>value+7,7);", "static U Pick<U>(Func<int,U> read,byte tag)=>read(0);static U Pick<U>(Func<bool,U> read,bool tag)=>read(false);");
        yield return Case("nonconstant_no_narrowing", "int tag=7;return Pick(value=>value?0:7,tag);", "static U Pick<U>(Func<int,U> read,byte tag)=>read(0);static U Pick<U>(Func<bool,U> read,int tag)=>read(false);");
        yield return Case("implicit_conversion", "return Pick(value=>value+7,new Token());", Picks, "struct Token{public static implicit operator int(Token value){Leaf marker=new(){Value=0};return marker.Value;}}", 1);
        yield return Case("view_conversion", "int[] values=[0];return Pick(value=>value+7,values);", "static U Pick<U>(Func<int,U> read,ReadOnlySpan<int> values)=>read(0);static U Pick<U>(Func<bool,U> read,ReadOnlySpan<bool> values)=>read(false);", allocations: 1);
        yield return Case("nullable", "int? tag=0;return Pick(value=>value+7,tag);", "static U Pick<U>(Func<int,U> read,int? tag)=>read(0);static U Pick<U>(Func<bool,U> read,bool? tag)=>read(false);");
        yield return Case("tuple_leaf", "return Pick((value=>value+7,0));", "static U Pick<U>((Func<int,U>,int) input)=>input.Item1(0);static U Pick<U>((Func<bool,U>,bool) input)=>input.Item1(false);");
        yield return Case("nested_tuple_leaf", "return Pick(((value=>value+7,0),true));", "static U Pick<U>(((Func<int,U>,int),bool) input)=>input.Item1.Item1(0);static U Pick<U>(((Func<bool,U>,bool),bool) input)=>input.Item1.Item1(false);");
        yield return Case("conditional_input", "bool flag=true;return Pick(value=>value+7,flag?0:1);", Picks);
        yield return Case("switch_input", "int key=0;return Pick(value=>value+7,key switch{0=>0,_=>1});", Picks);
        yield return Case("explicit_in", "int tag=0;return Pick(value=>value+7,in tag);", "static U Pick<U>(Func<int,U> read,in int tag)=>read(0);static U Pick<U>(Func<bool,U> read,in bool tag)=>read(false);");
        yield return Case("implicit_in_conversion", "return Pick(value=>value+7,(byte)0);", "static U Pick<U>(Func<int,U> read,in int tag)=>read(0);static U Pick<U>(Func<bool,U> read,in bool tag)=>read(false);");
        yield return Case("tuple_constant_narrowing", "return Pick((value=>value+7,7));", "static U Pick<U>((Func<int,U>,byte) input)=>input.Item1(0);static U Pick<U>((Func<bool,U>,bool) input)=>input.Item1(false);");
        yield return Case("explicit_ref", "int tag=0;return Pick(value=>value+7,ref tag);", "static U Pick<U>(Func<int,U> read,ref int tag)=>read(0);static U Pick<U>(Func<bool,U> read,ref bool tag)=>read(false);");
        yield return Case("explicit_out", "return Pick(value=>value+7,out int tag);", "static U Pick<U>(Func<int,U> read,out int tag){tag=0;return read(0);}static U Pick<U>(Func<bool,U> read,out bool tag){tag=false;return read(false);}");
        yield return Case("instance", "Reader reader=new();return reader.Pick(value=>value+7,0);", "", "struct Reader{public U Pick<U>(Func<int,U> read,int tag)=>read(0);public U Pick<U>(Func<bool,U> read,bool tag)=>read(false);}");
        yield return Case("extension", "return 0.Pick(value=>value+7);", "", "static class Extensions{public static U Pick<U>(this int tag,Func<int,U> read)=>read(0);public static U Pick<U>(this bool tag,Func<bool,U> read)=>read(false);}");
        yield return Case("after_output_inference", "return Pick(value=>value+7,Seven);", "static int Seven()=>7;static U Pick<T,U>(Func<int,U> read,Func<T> first,T tag=default)where T:unmanaged=>read(0);static U Pick<T,U>(Func<bool,U> read,Func<T> first,bool tag=false)where T:class=>read(false);");
        yield return Case("known_callback_result", "return Pick(value=>value+7,Read);", "static int Read()=>0;static U Pick<U>(Func<int,U> read,Func<int> first)=>read(0);static U Pick<U>(Func<bool,U> read,Func<bool> first)=>read(false);");
        yield return Case("known_callback_input", "return Pick(value=>value+7,Read);", "static int Read(int value)=>value;static U Pick<U>(Func<int,U> read,Func<int,int> first)=>read(0);static U Pick<U>(Func<bool,U> read,Func<bool,int> first)=>read(false);");
        yield return Case("owned_return", "return Pick(value=>new Leaf{Value=value+7},0).Value;", "static U Pick<U>(Func<int,U> read,int tag)=>read(0);static U Pick<U>(Func<bool,U> read,bool tag)=>read(false);", allocations: 1);
        yield return Case("argument_once", "int trace=0;int result=Pick(value=>value+6,Next(ref trace));return result+trace;", "static int Next(ref int trace){trace++;return 0;}"+Picks);
        yield return Case("dependent_interface_constraint", "return Apply(value=>value+7,new Choice());", "static U Apply<T,U>(Func<int,U> read,T value)where T:IChoice<T,U> =>read(0);", "interface IChoice<T,U>{static abstract U Read(T value);}struct Choice:IChoice<Choice,int>{public static int Read(Choice value)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Known_inputs_filter_candidates_before_shared_lambda_binding(string name, string source, int allocations)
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
    [InlineData("int tag=7;return Pick(value=>value+7,tag);", "static U Pick<U>(Func<int,U> read,byte tag)=>read(0);static U Pick<U>(Func<bool,U> read,bool tag)=>read(false);")]
    [InlineData("return Pick(value=>value+7,new Leaf());", Picks)]
    [InlineData("return Pick(value=>value+7,ref tag);", "static U Pick<U>(Func<int,U> read,ref int tag)=>read(0);static U Pick<U>(Func<bool,U> read,ref bool tag)=>read(false);")]
    [InlineData("byte tag=0;return Pick(value=>value+7,ref tag);", "static U Pick<U>(Func<int,U> read,ref int tag)=>read(0);static U Pick<U>(Func<bool,U> read,ref bool tag)=>read(false);")]
    [InlineData("return Pick(value=>7,0);", "static U Pick<U>(Func<int,U> read,int tag)=>read(0);static U Pick<U>(Func<bool,U> read,int tag)=>read(false);")]
    [InlineData("return Apply(value=>false,new Choice());", "static U Apply<T,U>(Func<int,U> read,T value)where T:IChoice<T,U> =>read(0);", "interface IChoice<T,U>{static abstract U Read(T value);}struct Choice:IChoice<Choice,int>{public static int Read(Choice value)=>7;}")]
    public void Filtering_does_not_invent_conversions_or_values(string body, string methods, string types = "")
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidCallbackCandidate",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;return Pick(value=>saved,0);", Picks, "SHP3058")]
    [InlineData("return Pick(value=>{int saved;return saved;},0);", Picks, "SHP2001")]
    [InlineData("Leaf item=new(){Value=7};int result=Pick(value=>value.Value,item,0);return item.Value;", "static U Pick<U>(Func<Leaf,U> read,Leaf value,int tag)=>read(value);static U Pick<U>(Func<bool,U> read,Leaf value,bool tag)=>read(false);", "OWN2001")]
    public void Selected_body_still_checks_safety(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_filtered_callback_returns_owned_value(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
