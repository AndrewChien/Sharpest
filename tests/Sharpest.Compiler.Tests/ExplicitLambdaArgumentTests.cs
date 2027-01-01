using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ExplicitLambdaArgumentTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Picks = "static int Pick(Func<int> read)=>read();static int Pick(Func<bool> read)=>0;";
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("return_signature", "return Pick(int () =>7);", Picks);
        yield return Case("static_block", "return Pick(static int () =>{return 7;});", Picks);
        yield return Case("parameter_signature", "return Pick(int (int value)=>value);", "static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<bool,int> read)=>0;");
        yield return Case("implicit_parameter", "return Pick(int (value)=>value);", "static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("byte_return", "return Pick(byte () =>7);", "static int Pick(Func<byte> read)=>read();static int Pick(Func<int> read)=>0;");
        yield return Case("void_return", "return Pick(void () =>{});", "static int Pick(Action read){read();return 7;}static int Pick(Func<int> read)=>0;");
        yield return Case("constructor", "Reader reader=new(int () =>7);return reader.Value;", "", "struct Reader{public int Value;public Reader(Func<int> read){Value=read();}public Reader(Func<bool> read){Value=0;}}");
        yield return Case("instance", "Reader reader=new();return reader.Pick(int () =>7);", "", "struct Reader{public int Pick(Func<int> read)=>read();public int Pick(Func<bool> read)=>0;}");
        yield return Case("extension", "return 0.Pick(int () =>7);", "", "static class Extensions{public static int Pick(this int self,Func<int> read)=>read();public static int Pick(this int self,Func<bool> read)=>0;}");
        yield return Case("tuple", "return Pick((int () =>7,0));", "static int Pick((Func<int>,int) input)=>input.Item1();static int Pick((Func<bool>,int) input)=>0;");
        yield return Case("conditional", "bool flag=true;return Pick(flag?(int () =>7):(int () =>0));", Picks);
        yield return Case("switch", "int key=0;return Pick(key switch{0=>int () =>7,_=>int () =>0});", Picks);
        yield return Case("generic_explicit", "return Pick<int>(int () =>7);", "static int Pick<T>(Func<int> read)=>read();static int Pick<T>(Func<bool> read)=>0;");
        yield return Case("generic_frozen", "return Forward(7);", "static int Forward<T>(T value)=>Pick(T (T item)=>item,value);static int Pick<T>(Func<T,T> read,T value)=>7;static int Pick<T>(Func<T,bool> read,T value)=>0;");
        yield return Case("same_signature_other_argument", "return Pick(int () =>7,0);", "static int Pick(First read,int tag)=>read();static int Pick(Second read,byte tag)=>0;", "delegate int First();delegate int Second();");
        yield return Case("tuple_tie", "return Pick((int () =>7,0));", "static int Pick((First,int) input)=>input.Item1();static int Pick((Second,byte) input)=>0;", "delegate int First();delegate int Second();");
        yield return Case("owned_return", "return Pick(Leaf () =>new(){Value=7}).Value;", "static Leaf Pick(Func<Leaf> read)=>read();static Leaf Pick(Func<int> read)=>new();", allocations: 1);
        yield return Case("ref_return", "int value=3;return Pick(ref int (ref int item)=>ref item,ref value);", "static int Pick(Ref read,ref int value){ref int result=ref read(ref value);result+=4;return value;}static int Pick(Value read,ref int value)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref int Ref(ref int item);delegate int Value(ref int item);");
        yield return Case("readonly_return", "int value=7;return Pick(ref readonly int (in int item)=>ref item,in value);", "static int Pick(Read read,in int value)=>read(in value);static int Pick(Value read,in int value)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref readonly int Read(in int item);delegate int Value(in int item);");
        yield return Case("unselected_contract", "return Pick(ReadOnlySpan<int> (ReadOnlySpan<int> left,ReadOnlySpan<int> right)=>left,0);", "static int Pick(Left read,int tag){int[] first=[7],second=[0];return read(first,second)[0];}static int Pick(Right read,byte tag)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ReadOnlySpan<int> Left(ReadOnlySpan<int> left,ReadOnlySpan<int> right);[return:Sharpest.CompilerServices.BorrowedFrom(\"right\")]delegate ReadOnlySpan<int> Right(ReadOnlySpan<int> left,ReadOnlySpan<int> right);", 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Explicit_signatures_match_csharp_and_keep_resources(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "same_signature_other_argument" or "tuple_tie" or "unselected_contract")
            Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Pick(int () =>false);", Picks, "")]
    [InlineData("return Pick(int () =>7);", "static int Pick(First read)=>7;static int Pick(Second read)=>0;", "delegate int First();delegate int Second();")]
    [InlineData("return Pick(byte () =>300);", "static int Pick(Func<byte> read)=>7;static int Pick(Func<int> read)=>0;", "")]
    [InlineData("return Pick(int (bool value)=>7);", "static int Pick(Func<int,int> read)=>7;static int Pick(Action read)=>0;", "")]
    public void Invalid_bodies_and_ambiguous_signatures_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidExplicitLambdaArgument",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};int result=Pick(int (Leaf item)=>item.Value,value);return value.Value;", "static int Pick(Func<Leaf,int> read,Leaf value)=>read(value);static int Pick(Func<int,int> read,Leaf value)=>0;", "", "OWN2001")]
    [InlineData("return 0;", "static int Bad(){int[] values=[7];return Pick(ReadOnlySpan<int> (ReadOnlySpan<int> left,ReadOnlySpan<int> right)=>right,values);}static int Pick(Left read,ReadOnlySpan<int> values)=>read(values,values)[0];static int Pick(Count read,ReadOnlySpan<int> values)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ReadOnlySpan<int> Left(ReadOnlySpan<int> left,ReadOnlySpan<int> right);delegate int Count(ReadOnlySpan<int> left,ReadOnlySpan<int> right);", "SHP3044")]
    [InlineData("int value=7;return Pick(int () =>value);", Picks, "", "SHP3058")]
    public void Selected_bodies_still_check_ownership_borrowing_and_capture(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_selected_body_keeps_owned_return(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
