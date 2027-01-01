using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MethodGroupArgumentTests
{
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Picks = "static int Pick(Func<int> read)=>read();static int Pick(Func<bool> read)=>0;";
    private const string Reads = "static int Seven()=>7;static int Zero()=>0;";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("return_signature", "return Pick(Seven);", Picks+Reads);
        yield return Case("qualified", "return Pick(Api.Seven);", Picks, "static class Api{public static int Seven()=>7;}");
        yield return Case("parameter_signature", "return Pick(Read);", "static int Read(int value)=>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<bool,int> read)=>0;");
        yield return Case("overloaded_group", "return Pick(Read);", "static int Read(int value)=>value;static bool Read(bool value)=>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("generic_inferred", "return Pick(Identity);", "static T Identity<T>(T value)=>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("generic_explicit", "return Pick(Identity<int>);", "static T Identity<T>(T value)=>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<bool,bool> read)=>0;");
        yield return Case("constructor", "Reader reader=new(Seven);return reader.Value;", Reads, "struct Reader{public int Value;public Reader(Func<int> read){Value=read();}public Reader(Func<bool> read){Value=0;}}");
        yield return Case("instance", "Reader reader=new();return reader.Pick(Seven);", Reads, "struct Reader{public int Pick(Func<int> read)=>read();public int Pick(Func<bool> read)=>0;}");
        yield return Case("extension", "return 0.Pick(Seven);", Reads, "static class Extensions{public static int Pick(this int self,Func<int> read)=>read();public static int Pick(this int self,Func<bool> read)=>0;}");
        yield return Case("tuple", "return Pick((Seven,0));", "static int Pick((Func<int>,int) input)=>input.Item1();static int Pick((Func<bool>,int) input)=>0;"+Reads);
        yield return Case("conditional", "bool flag=true;return Pick(flag?Seven:Zero);", Picks+Reads);
        yield return Case("switch", "int key=0;return Pick(key switch{0=>Seven,_=>Zero});", Picks+Reads);
        yield return Case("generic_outer_explicit", "return Pick<int>(Seven);", "static int Pick<T>(Func<int> read)=>read();static int Pick<T>(Func<bool> read)=>0;"+Reads);
        yield return Case("generic_outer_inferred", "return Pick(Identity,7);", "static T Identity<T>(T value)=>value;static int Pick<T>(Func<T,T> read,T value)=>7;static int Pick<T>(Func<T,bool> read,T value)=>0;");
        yield return Case("generic_owner", "return Pick(Api<int>.Identity);", "static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;", "struct Api<T>{public static T Identity(T value)=>value;}");
        yield return Case("local_shadow", "static int Seven()=>7;return Pick(Seven);", Picks+"static bool Seven()=>false;");
        yield return Case("generic_local", "static T Identity<T>(T value)=>value;return Pick(Identity);", "static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;");
        yield return Case("same_signature_other_argument", "return Pick(Seven,0);", "static int Pick(First read,int tag)=>read();static int Pick(Second read,byte tag)=>0;"+Reads, "delegate int First();delegate int Second();");
        yield return Case("generic_group_other_argument", "return Pick(Identity,7);", "static T Identity<T>(T value)=>value;static int Pick(Func<int,int> read,int tag)=>read(tag);static int Pick(Func<bool,bool> read,byte tag)=>0;");
        yield return Case("generic_group_frozen", "return Forward(7);", "static int Read<T>(T value)=>7;static int Read(int value)=>0;static int Forward<T>(T value)=>Pick(Read,value);static int Pick<T>(Func<T,int> read,T value)=>read(value);static int Pick<T>(Func<T,bool> read,T value)=>0;");
        yield return Case("owned_return", "return Pick(Make).Value;", "static Leaf Make()=>new(){Value=7};static Leaf Pick(Func<Leaf> read)=>read();static Leaf Pick(Func<int> read)=>new();", allocations: 1);
        yield return Case("ref_parameter", "int value=3;return Pick(Change,ref value);", "static int Change(ref int value){value+=4;return value;}static int Pick(Update read,ref int value)=>read(ref value);static int Pick(Read read,ref int value)=>0;", "delegate int Update(ref int value);delegate int Read(int value);");
        yield return Case("static_constraint", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T> =>Pick(T.Read);"+Picks, "interface INumber<T>where T:INumber<T>{static abstract int Read();}struct Number:INumber<Number>{public static int Read()=>7;}");
        yield return Case("compatible_return_before_specificity", "return Pick(Read);", "static bool Read(int value)=>false;static T Read<T>(T value)=>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Action read)=>0;");
        yield return Case("static_property", "return Pick(Api.Callback);", Picks, "static class Api{public static Func<int> Callback=>Seven;static int Seven()=>7;}");
        yield return Case("constraint_scalar_property", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T>{int key=0;bool flag=true;var value=key switch{0=>T.Value,_=>0};return flag?value:T.Value;}", "interface INumber<T>where T:INumber<T>{static abstract int Value{get;}}struct Number:INumber<Number>{public static int Value=>7;}");
        yield return Case("unselected_contract", "return Pick(First,0);", "static ReadOnlySpan<int> First(ReadOnlySpan<int> left,ReadOnlySpan<int> right)=>left;static int Pick(Left read,int tag){int[] first=[7],second=[0];return read(first,second)[0];}static int Pick(Right read,byte tag)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"left\")]delegate ReadOnlySpan<int> Left(ReadOnlySpan<int> left,ReadOnlySpan<int> right);[return:Sharpest.CompilerServices.BorrowedFrom(\"right\")]delegate ReadOnlySpan<int> Right(ReadOnlySpan<int> left,ReadOnlySpan<int> right);", 2);
        yield return Case("constraint_property", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T> =>Pick(T.Callback);"+Picks, "interface INumber<T>where T:INumber<T>{static abstract Func<int> Callback{get;}}struct Number:INumber<Number>{public static Func<int> Callback=>Seven;static int Seven()=>7;}");
        yield return Case("constrained_candidate", "return Pick(Read);", "static T Read<T>(T value)where T:struct =>value;static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<string,string> read)=>0;");
        yield return Case("ref_return_signature", "int value=3;return Pick(Same,ref value);", "static ref int Same(ref int value)=>ref value;static int Pick(Ref read,ref int value){ref int result=ref read(ref value);result+=4;return value;}static int Pick(Value read,ref int value)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref int Ref(ref int value);delegate int Value(ref int value);");
        yield return Case("out_signature", "return Pick(Make);", "static int Make(out int value){value=4;return 3;}static int Pick(Create read){return read(out int value)+value;}static int Pick(Read read)=>0;", "delegate int Create(out int value);delegate int Read(int value);");
        yield return Case("borrowed_return", "int[] values=[7];return Pick(Same,values);", "static ReadOnlySpan<int> Same(ReadOnlySpan<int> values)=>values;static int Pick(View read,ReadOnlySpan<int> values)=>read(values)[0];static int Pick(Count read,ReadOnlySpan<int> values)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"values\")]delegate ReadOnlySpan<int> View(ReadOnlySpan<int> values);delegate int Count(ReadOnlySpan<int> values);", 1);
        yield return Case("static_generic_constraint", "return Forward<Number>();", "static int Forward<T>()where T:INumber<T> =>Pick(T.Read);static int Pick(Func<int,int> read)=>read(7);static int Pick(Func<int,bool> read)=>0;", "interface INumber<T>where T:INumber<T>{static abstract U Read<U>(U value);}struct Number:INumber<Number>{public static U Read<U>(U value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Candidate_signatures_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "generic_group_frozen" or "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_candidates_preserve_generic_binding_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};int result=Pick(Read,value);return value.Value;", "static int Read(Leaf value)=>value.Value;static int Pick(Func<Leaf,int> read,Leaf value)=>read(value);static int Pick(Func<int,int> read,Leaf value)=>0;", "", "OWN2001")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Other(ReadOnlySpan<int> first,ReadOnlySpan<int> second)=>second;static int Bad(){int[] values=[7];return Pick(Other,values);}static int Pick(Narrow read,ReadOnlySpan<int> value)=>read(value,value)[0];static int Pick(Count read,ReadOnlySpan<int> value)=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"first\")]delegate ReadOnlySpan<int> Narrow(ReadOnlySpan<int> first,ReadOnlySpan<int> second);delegate int Count(ReadOnlySpan<int> first,ReadOnlySpan<int> second);", "SHP3044")]
    public void Selected_targets_keep_ownership_and_borrow_contract_checks(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("return Pick(Read);", "static int Read(int value)=>value;static int Pick(Func<bool,bool> read)=>7;static int Pick(Action read)=>0;", "")]
    [InlineData("return Pick(Seven);", "static int Seven()=>7;static int Pick(First read)=>7;static int Pick(Second read)=>0;", "delegate int First();delegate int Second();")]
    [InlineData("return Pick(Zero);", "static T Zero<T>()=>default;static int Pick(Func<int> read)=>7;static int Pick(Func<bool> read)=>0;", "")]
    [InlineData("return Pick(Identity);", "static T Identity<T>(T value)where T:struct =>value;static int Pick(Func<string,string> read)=>7;static int Pick(Action read)=>0;", "")]
    [InlineData("return Pick(Read);", "static bool Read(int value)=>false;static bool Read<T>(T value)=>false;static int Pick(Func<int,int> read)=>7;static int Pick(Action read)=>0;", "")]
    public void Missing_ambiguous_and_incompatible_groups_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidMethodGroupArgument",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
