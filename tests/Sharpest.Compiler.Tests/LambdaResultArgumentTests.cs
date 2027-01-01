using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LambdaResultArgumentTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Picks = "static int Pick(Func<int> read)=>read();static int Pick(Func<bool> read)=>0;";
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("return_type", "return Pick(() =>7);", Picks);
        yield return Case("block_return", "return Pick(() =>{int value=7;return value;});", Picks);
        yield return Case("block_branches", "return Pick(value=>{if(value)return 7;else return 0;});", "static int Pick(Func<bool,int> read)=>read(true);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("block_void", "return Pick(() =>{});", "static int Pick(Action read){read();return 7;}static int Pick(Func<int> read)=>0;");
        yield return Case("block_statements_void", "return Pick(() =>{int value=0;value++;},0);", "static int Pick(Action read,byte tag){read();return 7;}static int Pick(Func<int> read,int tag)=>0;");
        yield return Case("block_nonreturning", "return Pick(() =>{while(true){};},0);", "static int Pick(Func<int> read,int tag)=>7;static int Pick(Func<bool> read,byte tag)=>0;");
        yield return Case("block_constant_loop", "return Pick(() =>{while(1==1){if(false)break;};},0);", "static int Pick(Func<int> read,int tag)=>7;static int Pick(Func<bool> read,byte tag)=>0;");
        yield return Case("block_scoped_constant", "return Pick(() =>{{const int seven=7;return seven;}});", "static int Pick(Func<byte> read)=>read();static int Pick(Func<bool> read)=>0;");
        yield return Case("block_bare_return", "return Pick(() =>{return;});", "static int Pick(Action read){read();return 7;}static int Pick(Func<int> read)=>0;");
        yield return Case("block_numeric", "return Pick(value=>{if(value)return (byte)7;return 0;});", "static int Pick(Func<bool,int> read)=>read(true);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("block_common_before_constant", "return Pick(value=>{if(value)return (byte)7;return 0;});", "static int Pick(Func<bool,int> read)=>read(true);static int Pick(Func<bool,byte> read)=>0;");
        yield return Case("block_owned", "return Pick(() =>{Leaf value=new(){Value=7};return value;}).Value;", "static Leaf Pick(Func<Leaf> read)=>read();static Leaf Pick(Func<int> read)=>new();", allocations: 1);
        yield return Case("block_output", "return Pick(() =>{int result=Read(out int value);return result+value;});", Picks+"static int Read(out int value){value=4;return 3;}");
        yield return Case("block_nested_function", "return Pick(() =>{static bool False()=>false;return False()?0:7;});", Picks);
        yield return Case("block_switch", "return Pick(value=>{switch(value){case 0:return 7;default:return 0;}});", "static int Pick(Func<int,int> read)=>read(0);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("block_while", "return Pick(value=>{while(value<1){return 7;}return 0;});", "static int Pick(Func<int,int> read)=>read(0);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("block_do", "return Pick(value=>{do{return 7;}while(value);});", "static int Pick(Func<bool,int> read)=>read(false);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("block_for", "return Pick(value=>{for(int n=0;n<value;n++){return 7;}return 0;});", "static int Pick(Func<int,int> read)=>read(1);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("bool_result", "return Pick(() =>true);", "static int Pick(Func<bool> read)=>read()?7:0;static int Pick(Func<int> read)=>0;");
        yield return Case("implicit_parameter", "return Pick(value=>value+1);", "static int Pick(Func<int,int> read)=>read(6);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("explicit_parameter", "return Pick((int value)=>value+1);", "static int Pick(Func<int,int> read)=>read(6);static int Pick(Func<bool,int> read)=>0;");
        yield return Case("int_before_byte", "return Pick(() =>7);", "static int Pick(Func<int> read)=>read();static int Pick(Func<byte> read)=>0;");
        yield return Case("byte_before_int", "return Pick(() =>(byte)7);", "static int Pick(Func<byte> read)=>read();static int Pick(Func<int> read)=>0;");
        yield return Case("value_before_void", "return Pick(() =>Seven());", "static int Seven()=>7;static int Pick(Func<int> read)=>read();static int Pick(Action read)=>0;");
        yield return Case("void_result", "return Pick(() =>Nothing());", "static void Nothing(){}static int Pick(Action read){read();return 7;}static int Pick(Func<int> read)=>0;");
        yield return Case("constructor", "Reader reader=new(() =>7);return reader.Value;", "", "struct Reader{public int Value;public Reader(Func<int> read){Value=read();}public Reader(Func<bool> read){Value=0;}}");
        yield return Case("instance", "Reader reader=new();return reader.Pick(() =>7);", "", "struct Reader{public int Pick(Func<int> read)=>read();public int Pick(Func<bool> read)=>0;}");
        yield return Case("extension", "return 0.Pick(() =>7);", "", "static class Extensions{public static int Pick(this int self,Func<int> read)=>read();public static int Pick(this int self,Func<bool> read)=>0;}");
        yield return Case("tuple_argument", "return Pick((() =>7,0));", "static int Pick((Func<int>,int) input)=>input.Item1();static int Pick((Func<bool>,int) input)=>0;");
        yield return Case("conditional_argument", "bool flag=true;return Pick(flag?(() =>7):(() =>0));", Picks);
        yield return Case("switch_argument", "int key=0;return Pick(key switch{0=>() =>7,_=>() =>0});", Picks);
        yield return Case("generic_inferred", "return Forward(7);", "static int Forward<T>(T value)=>Pick(item=>item,value);static int Pick<T>(Func<T,T> read,T value)=>7;static int Pick<T>(Func<T,bool> read,T value)=>0;");
        yield return Case("generic_body_frozen", "return Forward(7);", "static int Read<T>(T value)=>7;static int Read(int value)=>0;static int Forward<T>(T value)=>Pick(item=>Read(item),value);static int Pick<T>(Func<T,int> read,T value)=>read(value);static int Pick<T>(Func<T,bool> read,T value)=>0;");
        yield return Case("same_signature_other_argument", "return Pick(() =>7,0);", "static int Pick(First read,int tag)=>read();static int Pick(Second read,byte tag)=>0;", "delegate int First();delegate int Second();");
        yield return Case("owned_return", "return Pick(() =>new Leaf{Value=7}).Value;", "static Leaf Pick(Func<Leaf> read)=>read();static Leaf Pick(Func<int> read)=>new();", allocations: 1);
        yield return Case("nested_lambda", "return Pick(() =>(Func<int>)(() =>7));", "static int Pick(Func<Func<int>> read)=>read()();static int Pick(Func<int> read)=>0;");
        yield return Case("output_local", "return Pick(() =>Read(out int value)+value);", Picks+"static int Read(out int value){value=4;return 3;}");
        yield return Case("conditional_result", "return Pick(value=>value?7:0);", "static int Pick(Func<bool,int> read)=>read(true);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("switch_result", "return Pick(value=>value switch{0=>7,_=>0});", "static int Pick(Func<int,int> read)=>read(0);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("switch_narrow_result", "return Pick(value=>value switch{0=>7,_=>0});", "static int Pick(Func<int,byte> read)=>read(0);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("tuple_result", "return Pick(() =>(3,4));", "static int Pick(Func<(int,int)> read){var result=read();return result.Item1+result.Item2;}static int Pick(Func<int> read)=>0;");
        yield return Case("user_result_conversion", "return Pick(() =>new Number(7));", "static int Pick(Func<int> read)=>read();static int Pick(Func<bool> read)=>0;", "readonly struct Number{public readonly int Value;public Number(int value){Value=value;}public static implicit operator int(Number value)=>value.Value;}");
        yield return Case("contextual_null", "return Pick(() =>null);", "static int Pick(Func<int?> read)=>read().HasValue?0:7;static int Pick(Func<int> read)=>0;");
        yield return Case("borrowed_conditional", "int[] values=[7];return Pick((bool flag,ReadOnlySpan<int> first,ReadOnlySpan<int> second)=>flag?first:second,values);", "static int Pick(Select read,ReadOnlySpan<int> values)=>read(true,values,values)[0];static int Pick(Count read,ReadOnlySpan<int> values)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"first\",\"second\")]delegate ReadOnlySpan<int> Select(bool flag,ReadOnlySpan<int> first,ReadOnlySpan<int> second);delegate int Count(bool flag,ReadOnlySpan<int> first,ReadOnlySpan<int> second);", 1);
        yield return Case("unselected_contract", "return Pick((ReadOnlySpan<int> left,ReadOnlySpan<int> right)=>left,0);", "static int Pick(Left read,int tag){int[] first=[7],second=[0];return read(first,second)[0];}static int Pick(Right read,byte tag)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ReadOnlySpan<int> Left(ReadOnlySpan<int> left,ReadOnlySpan<int> right);[return:Sharpest.CompilerServices.BorrowedFrom(\"right\")]delegate ReadOnlySpan<int> Right(ReadOnlySpan<int> left,ReadOnlySpan<int> right);", 2);
        yield return Case("different_contract_return", "int[] values=[7];return Pick((ReadOnlySpan<int> items)=>items,values);", "static int Pick(View read,ReadOnlySpan<int> values)=>read(values)[0];static int Pick(Count read,ReadOnlySpan<int> values)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"items\")]delegate ReadOnlySpan<int> View(ReadOnlySpan<int> items);delegate int Count(ReadOnlySpan<int> items);", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Natural_results_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "same_signature_other_argument" or "unselected_contract" or "owned_return")
            Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        if (name == "nested_lambda")
            Assert.Equal(2, compilation.Hir!.Functions.Count(f => f.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal)));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Pick(() =>7);", "static int Pick(First read)=>7;static int Pick(Second read)=>0;", "delegate int First();delegate int Second();")]
    [InlineData("return Pick(() =>false);", "static int Pick(Func<int> read)=>7;static int Pick(Func<byte> read)=>0;", "")]
    [InlineData("return Pick(() =>7);", "static int Pick(Action read)=>7;static int Pick(Action<int> read)=>0;", "")]
    [InlineData("return Pick(value=>{if(value)return 7;});", "static int Pick(Func<bool,int> read)=>7;static int Pick(Action<bool> read)=>0;", "")]
    [InlineData("return Pick(value=>{if(value)return 7;return false;});", "static int Pick(Func<bool,int> read)=>7;static int Pick(Func<bool,bool> read)=>0;", "")]
    [InlineData("return Pick(() =>{while(true){};});", "static int Pick(Func<int> read)=>7;static int Pick(Func<bool> read)=>0;", "")]
    public void Invalid_and_ambiguous_results_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidLambdaResultArgument",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int value=7;return Pick(() =>value);", Picks, "", "SHP3058")]
    [InlineData("Leaf value=new(){Value=7};int result=Pick(item=>item.Value,value);return value.Value;", "static int Pick(Func<Leaf,int> read,Leaf value)=>read(value);static int Pick(Func<Leaf,bool> read,Leaf value)=>0;", "", "OWN2001")]
    [InlineData("return 0;", "static int Bad(){int[] values=[7];return Pick((ReadOnlySpan<int> left,ReadOnlySpan<int> right)=>right,values);}static int Pick(Left read,ReadOnlySpan<int> values)=>read(values,values)[0];static int Pick(Count read,ReadOnlySpan<int> values)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ReadOnlySpan<int> Left(ReadOnlySpan<int> left,ReadOnlySpan<int> right);delegate int Count(ReadOnlySpan<int> left,ReadOnlySpan<int> right);", "SHP3044")]
    [InlineData("return Pick(() =>{int value;return value;});", Picks, "", "SHP2001")]
    [InlineData("return Pick(() =>Read(out int value))+value;", Picks+"static int Read(out int value){value=0;return 7;}", "", "SHP1002")]
    public void Selected_bodies_keep_ownership_borrowing_and_capture_checks(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_inferred_body_preserves_owned_return(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
