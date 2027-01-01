using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RefLambdaInferenceTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Alias = "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref T Alias<T>(ref int item);";
    private const string Apply = "static T Apply<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}";
    private static string Source(string body, string methods, string types = Alias) =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = Apply, string types = Alias, int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("expression", "return Apply((ref int item)=>ref item);");
        yield return Case("static", "return Apply(static (ref int item)=>ref item);");
        yield return Case("block", "return Apply((ref int item)=>{return ref item;});");
        yield return Case("block_returns", "return Apply((ref int item)=>{if(item==7)return ref item;return ref item;});");
        yield return Case("named", "return Apply(read:(ref int item)=>ref item);");
        yield return Case("readonly", "return Apply((in int item)=>ref item);", "static T Apply<T>(Alias<T> read)where T:unmanaged{int value=7;return read(in value);}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref readonly T Alias<T>(in int item);");
        yield return Case("readonly_block", "return Apply((in int item)=>{return ref item;});", "static T Apply<T>(Alias<T> read)where T:unmanaged{int value=7;return read(in value);}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref readonly T Alias<T>(in int item);");
        yield return Case("conditional_ref", "return Apply((ref int left,ref int right,bool flag)=>ref (flag?ref left:ref right));", "static T Apply<T>(Alias<T> read)where T:unmanaged{int first=7,second=0;return read(ref first,ref second,true);}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\",\"right\")]delegate ref T Alias<T>(ref int left,ref int right,bool flag);");
        yield return Case("tuple", "return Read(((ref int item)=>ref item,0));", "static T Read<T>((Alias<T>,int) input)where T:unmanaged{int value=7;return input.Item1(ref value);}");
        yield return Case("ref_call", "return Apply((ref int item)=>ref Same(ref item));", Apply+"static ref int Same(ref int item)=>ref item;");
        yield return Case("chain", "return Compose((ref int item)=>ref item,value=>value);", "static U Compose<T,U>(Alias<T> first,Func<T,U> second)where T:unmanaged{int value=7;return second(first(ref value));}");
        yield return Case("instance", "Reader reader=new();return reader.Apply((ref int item)=>ref item);", "", "struct Reader{public T Apply<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}}"+Alias);
        yield return Case("extension", "return 7.Apply((ref int item)=>ref item);", "", "static class Extensions{public static T Apply<T>(this int value,Alias<T> read)where T:unmanaged=>read(ref value);}"+Alias);
        yield return Case("local", "static T Make<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}return Make((ref int item)=>ref item);", "");
        yield return Case("known_result_candidate", "return Pick((ref int item)=>ref item);", "static T Pick<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}static int Pick(Other read)=>0;", Alias+"[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref bool Other(ref int item);");
        yield return Case("ordinary_result_candidate", "return Pick((ref int item)=>ref item);", "static int Pick(Alias<int> read){int value=7;return read(ref value);}static int Pick(Other read)=>0;", Alias+"[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref bool Other(ref int item);");
        yield return Case("conditional_targets", "bool flag=true;return Pick(flag?((ref int item)=>ref item):((ref int item)=>ref item));", "static int Pick(Alias<int> read){int value=7;return read(ref value);}static int Pick(Other read)=>0;", Alias+"[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref bool Other(ref int item);");
        yield return Case("generic_body_frozen", "return Forward(7);", "static ref T Same<T>(ref T item)=>ref item;static ref int Same(ref int item){item=0;return ref item;}static T Forward<T>(T value)where T:unmanaged=>Read((ref T item)=>ref Same(ref item),value);static U Read<T,U>(Access<T,U> read,T value)where T:unmanaged where U:unmanaged=>read(ref value);", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref U Access<T,U>(ref T item);");
        yield return Case("argument_once", "int trace=0;int result=Read((ref int item)=>ref item,Next(ref trace));return result+trace;", "static int Next(ref int trace){trace++;return 6;}static T Read<T>(Alias<T> read,int value)where T:unmanaged=>read(ref value);");
        yield return Case("owned_reference", "return Read((ref Leaf item)=>ref item);", "static int Read<T>(Owner<T> read)where T:class{Leaf value=new(){Value=7};ref T alias=ref read(ref value);return value.Value;}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref T Owner<T>(ref Leaf item);", 1);
        yield return Case("mutate_result", "var read=Keep((ref int item)=>ref item);int value=3;read(ref value)=7;return value;", "static Alias<T> Keep<T>(Alias<T> read)=>read;");
        yield return Case("mixed_bounds", "return Combine((ref int item)=>ref item,()=>(byte)0);", "static T Combine<T>(Alias<T> read,Func<T> other)where T:unmanaged{int value=7;other();return read(ref value);}");
        yield return Case("reverse_mixed_bounds", "return Combine(()=>(byte)0,(ref int item)=>ref item);", "static T Combine<T>(Func<T> other,Alias<T> read)where T:unmanaged{int value=7;other();return read(ref value);}");
        yield return Case("unselected_contract", "return Pick((ref int left,ref int right)=>ref left,0);", "static T Pick<T>(Left<T> read,int tag)where T:unmanaged{int first=7,second=0;return read(ref first,ref second);}static int Pick<T>(Right<T> read,byte tag)where T:unmanaged=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ref T Left<T>(ref int left,ref int right);[return:Sharpest.CompilerServices.BorrowedFrom(\"right\")]delegate ref T Right<T>(ref int left,ref int right);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reference_result_inference_matches_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Contains(compilation.Hir!.Functions, body => body.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal) && body.Symbol.ReturnMode != ParameterMode.Value);
        if (name is "known_result_candidate" or "ordinary_result_candidate" or "unselected_contract")
            Assert.Single(compilation.Hir.Functions, body => body.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Apply((ref int item)=>item);", Apply, Alias)]
    [InlineData("return Apply((ref int item)=>ref (item+1));", Apply, Alias)]
    [InlineData("return Apply((ref int item)=>{if(item==7)return ref item;return item;});", Apply, Alias)]
    [InlineData("return Apply((ref int item)=>ref item);", "static int Apply<T>(Alias<T> read)where T:class=>7;", Alias)]
    [InlineData("return Apply((ref int left,ref byte right,bool flag)=>{if(flag)return ref left;return ref right;});", "static int Apply<T>(Alias<T> read)=>7;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\",\"right\")]delegate ref T Alias<T>(ref int left,ref byte right,bool flag);")]
    [InlineData("return Merge((ref byte left)=>ref left,(ref int right)=>ref right);", "static int Merge<T>(First<T> first,Second<T> second)=>7;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ref T First<T>(ref byte left);[return:Sharpest.CompilerServices.BorrowedFrom(\"right\")]delegate ref T Second<T>(ref int right);")]
    public void Invalid_reference_results_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidRefLambdaInference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;return Apply((ref int item)=>ref saved);", Apply, Alias, "SHP3058")]
    [InlineData("return Apply((ref int item)=>{int saved=7;return ref saved;});", Apply, Alias, "SHP3010")]
    [InlineData("return Apply((ref int item)=>{int saved;int other=saved;return ref item;});", Apply, Alias, "SHP2001")]
    [InlineData("return Apply((in int item)=>ref item);", "static int Apply<T>(Alias<T> read)where T:unmanaged=>7;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref T Alias<T>(in int item);", "SHP3006")]
    [InlineData("return Apply((ref int left,ref int right)=>ref right);", "static int Apply<T>(Alias<T> read)where T:unmanaged=>7;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ref T Alias<T>(ref int left,ref int right);", "SHP3044")]
    public void Inference_preserves_reference_safety(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned_reference" or "mutate_result")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_inferred_reference_keeps_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
