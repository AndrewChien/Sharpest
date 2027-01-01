using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MethodGroupGenericInferenceTests
{
    private const string Create = "static T Create<T>(Func<T> read)=>read();";
    private const string Map = "static U Map<T,U>(Func<T,U> read,T value)=>read(value);";
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("factory", "return Create(Seven);", Create+"static int Seven()=>7;");
        yield return Case("qualified", "return Create(Api.Seven);", Create, "static class Api{public static int Seven()=>7;}");
        yield return Case("parenthesized", "return Create((Seven));", Create+"static int Seven()=>7;");
        yield return Case("generic_group", "return Map(Identity,7);", Map+"static T Identity<T>(T value)=>value;");
        yield return Case("explicit_generic_group", "return Create(Zero<int>)+7;", Create+"static T Zero<T>()where T:unmanaged=>default;");
        yield return Case("named", "return Map(value:7,read:Identity);", Map+"static T Identity<T>(T value)=>value;");
        yield return Case("overloaded_inputs", "return Map(Read,6);", Map+"static int Read(int value)=>value+1;static bool Read(bool value)=>value;");
        yield return Case("specificity_before_output", "return Use(Map(Read,7));", Map+"static bool Read(int value)=>false;static T Read<T>(T value)=>value;static int Use(bool value)=>7;static int Use(int value)=>0;");
        yield return Case("lambda_then_method", "return Compose(Identity,() =>7);", "static U Compose<T,U>(Func<T,U> second,Func<T> first)=>second(first());static T Identity<T>(T value)=>value;");
        yield return Case("method_then_lambda", "return Compose(value=>value+1,Six);", "static U Compose<T,U>(Func<T,U> second,Func<T> first)=>second(first());static int Six()=>6;");
        yield return Case("method_chain", "return Compose(Identity,Seven);", "static U Compose<T,U>(Func<T,U> second,Func<T> first)=>second(first());static T Identity<T>(T value)=>value;static int Seven()=>7;");
        yield return Case("tuple", "return Read((Seven,0));", "static T Read<T>((Func<T>,int) input)=>input.Item1();static int Seven()=>7;");
        yield return Case("user_delegate", "return Read(Seven);", "static T Read<T>(Factory<T> read)=>read();static int Seven()=>7;", "delegate T Factory<T>();");
        yield return Case("instance_outer", "Reader reader=new();return reader.Create(Seven);", "static int Seven()=>7;", "struct Reader{public T Create<T>(Func<T> read)=>read();}");
        yield return Case("extension_outer", "return 7.Map(Identity);", "static T Identity<T>(T value)=>value;", "static class Extensions{public static U Map<T,U>(this T value,Func<T,U> read)=>read(value);}");
        yield return Case("local_group", "static int Seven()=>7;return Create(Seven);", Create);
        yield return Case("local_outer", "static T Read<T>(Func<T> read)=>read();return Read(Seven);", "static int Seven()=>7;");
        yield return Case("generic_owner", "return Create(Api<int>.Seven);", Create, "struct Api<T>{public static int Seven()=>7;}");
        yield return Case("generic_body_frozen", "return Forward(7);", Map+"static int Read<T>(T value)=>7;static bool Read(int value)=>false;static int Forward<T>(T value)=>Map(Read,value);");
        yield return Case("owned_return", "return Create(Make).Value;", Create+"static Leaf Make()=>new(){Value=7};", allocations: 1);
        yield return Case("array_shape", "return Read(Make);", "static T Read<T>(Func<T[]> read)where T:unmanaged{T[] values=read();return values[0];}static int[] Make()=>new int[]{7};", allocations: 1);
        yield return Case("mixed_numeric_bounds", "return Use(Pair(() =>(byte)7,Zero));", "static int Zero()=>0;static T Pair<T>(Func<T> first,Func<T> second)=>second();static int Use(int value)=>value+7;static int Use(byte value)=>0;");
        yield return Case("ref_input", "return Apply(Read);", "static int Read(ref int value)=>value;static T Apply<T>(Read<T> read){int value=7;return read(ref value);}", "delegate T Read<T>(ref int value);");
        yield return Case("out_input", "return Apply(Read);", "static int Read(out int value){value=0;return 7;}static T Apply<T>(Read<T> read){int value;return read(out value);}", "delegate T Read<T>(out int value);");
        yield return Case("ref_result", "return Apply(Alias);", "static ref int Alias(ref int value)=>ref value;static int Apply<T>(Alias<T> read)where T:unmanaged{int value=7;read(ref value);return value;}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref T Alias<T>(ref int value);");
        yield return Case("static_constraint", "return Forward<Number>();", Create+"static int Forward<T>()where T:INumber<T> =>Create(T.Read);", "interface INumber<T>where T:INumber<T>{static abstract int Read();}struct Number:INumber<Number>{public static int Read()=>7;}");
        yield return Case("borrowed_result", "return Apply(View);", "static ReadOnlySpan<int> View(ReadOnlySpan<int> value)=>value;static int Apply<T>(View<T> read)where T:unmanaged{int[] values=[7];return read(values).Length+6;}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<int> value);", 1);
        yield return Case("invalid_group_candidate", "return Pick(Read,value=>value+7,0);", "static int Read(int value)=>value;static U Pick<T,U>(Func<bool,T> first,Func<bool,U> second,int tag)=>second(false);static U Pick<T,U>(Func<int,T> first,Func<int,U> second,byte tag)=>second(0);");
        yield return Case("constraints_filter", "return Pick(Seven);", "static int Seven()=>7;static int Pick<T>(Func<T> read)where T:unmanaged=>7;static int Pick<T>(Func<T> read,int tag=0)where T:class=>0;");
        yield return Case("ordinary_argument_once", "int trace=0;int result=Map(Identity,Next(ref trace));return result+trace;", Map+"static T Identity<T>(T value)=>value;static int Next(ref int trace){trace++;return 6;}");
        yield return Case("unselected_borrow_contract", "return Pick(First,0);", "static ReadOnlySpan<int> First(ReadOnlySpan<int> first,ReadOnlySpan<int> second)=>first;static int Pick<T>(Left<T> read,int tag)where T:unmanaged{int[] values=[7];return read(values,values).Length+6;}static int Pick<T>(Right<T> read,byte tag)where T:unmanaged=>0;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"first\")]delegate ReadOnlySpan<T> Left<T>(ReadOnlySpan<int> first,ReadOnlySpan<int> second);[return:Sharpest.CompilerServices.BorrowedFrom(\"second\")]delegate ReadOnlySpan<T> Right<T>(ReadOnlySpan<int> first,ReadOnlySpan<int> second);", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Output_inference_matches_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name == "specificity_before_output")
        {
            Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Name == "Read");
            Assert.DoesNotContain(compilation.Hir.Functions, body => body.Symbol.Name.StartsWith("<overload:Read:", StringComparison.Ordinal));
        }
        if (name == "generic_body_frozen")
            Assert.Contains(compilation.Hir!.Functions, body => body.Symbol.Name == "Read<int>");
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Create(Zero);", Create+"static T Zero<T>()where T:unmanaged=>default;")]
    [InlineData("return Apply(Identity);", "static int Apply<T,U>(Func<T,U> read)=>7;static T Identity<T>(T value)=>value;")]
    [InlineData("return Apply(Read);", "static int Apply<T>(Func<int,int,T> read)=>7;static T Read<T>(T left,int right)=>left;static T Read<T>(int left,T right)=>right;")]
    [InlineData("return Create(Make);", "static int Create<T>(Func<T> read)where T:unmanaged=>7;static Leaf Make()=>new();")]
    [InlineData("return Apply(Read);", "static int Apply<T>(Read<T> read)=>7;static int Read(int value)=>value;", "delegate T Read<T>(ref int value);")]
    [InlineData("return Pair(Seven,Zero);", "static byte Seven()=>7;static int Zero()=>0;static T Pair<T>(Func<T> first,Func<T> second)where T:unmanaged=>default;")]
    [InlineData("return Create(Api.Seven);", Create, "static class Api{private static int Seven()=>7;}")]
    public void Missing_ambiguous_and_incompatible_groups_are_rejected(string body, string methods, string types = "")
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidMethodGroupGenericInference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};int result=Map(Read,value);return value.Value;", Map+"static int Read(Leaf value)=>value.Value;", "", "OWN2001")]
    [InlineData("return 0;", "static int Bad(){int value=7;return Create(Read);static int Read()=>value;}"+Create, "", "SHP3058")]
    [InlineData("return Apply(Other);", "static ReadOnlySpan<int> Other(ReadOnlySpan<int> first,ReadOnlySpan<int> second)=>second;static int Apply<T>(View<T> read)where T:unmanaged{int[] values=[7];return read(values,values).Length+6;}", "[return:Sharpest.CompilerServices.BorrowedFrom(\"first\")]delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<int> first,ReadOnlySpan<int> second);", "SHP3044")]
    public void Selected_groups_keep_safety_checks(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] == "owned_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_inferred_group_returns_owned_value(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
