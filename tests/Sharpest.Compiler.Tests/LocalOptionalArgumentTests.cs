using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LocalOptionalArgumentTests
{
    private static string Source(string body, string methods = "") => """
        using System;
        public class Leaf{public int Value;}
        enum Token{Seven=7}
        struct Pair{public int Value;}
        static class Program{
            const int Fallback=7;
            static int Mark(ref int trace,int n){trace=trace*10+n;return n;}
        """ + methods + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["forward", "return Read();static int Read(int value=7)=>value;", "", 0];
        yield return ["gap", "return Read(last:4);static int Read(int first=1,int middle=2,int last=3)=>first+middle+last;", "", 0];
        yield return ["named_order", "int trace=0;int result=Read(last:Mark(ref trace,1),first:Mark(ref trace,2));return trace==12?result:0;static int Read(int first=1,int middle=4,int last=3)=>first+middle+last;", "", 0];
        yield return ["in", "return Read();static int Read(in int value=7)=>value;", "", 0];
        yield return ["ref_out", "int value=0;Set(ref value,out int other);return value+other;static void Set(ref int value,out int other,int amount=3){value=amount;other=amount+1;}", "", 0];
        yield return ["string", "return Read()+Read();static int Read(string text=\"seven\")=>text==\"seven\"?3:0;", "", 0, 6];
        yield return ["nullable", "return Read();static int Read(Leaf? value=null)=>value is null?7:0;", "", 0];
        yield return ["copy_default", "return Read();static int Read(Pair value=default)=>value.Value+7;", "", 0];
        yield return ["enum", "return Read();static int Read(Token value=Token.Seven)=>(int)value;", "", 0];
        yield return ["member_const", "return Read();static int Read(int value=Fallback)=>value;", "", 0];
        yield return ["parameter_member_name", "return Read();static int Read(int Fallback=Fallback)=>Fallback;", "", 0];
        yield return ["parameter_local_name", "const int Number=7;return Read();static int Read(int Number=Number)=>Number;", "", 0];
        yield return ["arm_scope", "int zero=0 switch{int Fallback=>Fallback};return Read()+zero;static int Read(int value=Fallback)=>value;", "", 0];
        yield return ["local_const", "const int Number=7;return Read();static int Read(int value=Number)=>value;", "", 0];
        yield return ["call_before_const", "return Read();const int Number=7;static int Read(int value=Number)=>value;", "", 0];
        yield return ["const_chain", "return Read();const int First=3,Second=First+4;static int Read(int value=Second)=>value;", "", 0];
        yield return ["const_text", "return Read();const string Text=\"sev\"+\"en\";static int Read(string value=Text)=>value==\"seven\"?7:0;", "", 0];
        yield return ["nested_const", "const int Number=7;{return Read();static int Read(int value=Number)=>value;}", "", 0];
        yield return ["caller_shadow", "{int Fallback=3;return Read()+Fallback-3;}static int Read(int value=Fallback)=>value;", "", 0];
        yield return ["generic", "return Read(7);static T Read<T>(T value,bool take=true,T fallback=default)where T:unmanaged=>take?value:fallback;", "", 0];
        yield return ["generic_omitted", "return Zero<int>()+7;static T Zero<T>(T value=default(T))where T:unmanaged=>value;", "", 0];
        yield return ["outer_generic", "return Outer<int>();", "static int Outer<T>()where T:unmanaged{return Read()+7;static int Read(T value=default(T))=>0;}", 0];
        yield return ["nested_generic", "return Outer<int>();static int Outer<T>()where T:unmanaged{return Read<T>();static int Read<U>(U value=default(U))where U:unmanaged=>7;}", "", 0];
        yield return ["generic_const", "return Outer<int>();const int Number=7;static int Outer<T>(){return Read();static int Read(int value=Number)=>value;}", "", 0];
        yield return ["owned", "return Read(new Leaf{Value=7});static int Read(Leaf value,int ignored=0)=>value.Value;", "", 1];
        yield return ["callback", "Func<int,int> callback=Read;return callback(7);static int Read(int value=3)=>value;", "", 0];
        yield return ["recursive", "return Read(3);static int Read(int n,int value=7)=>n==0?value:Read(n-1);", "", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Defaults_match_csharp_values_and_resources(string name, string body, string methods, int allocations, int expected = 7)
    {
        _ = name;
        var source = Source(body, methods);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "named_order" or "in" or "ref_out" or "call_before_const" or "nested_generic" or "owned")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_calls_expand_defaults_without_environments(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("return 0;static int Bad(ref int value=7)=>value;", "SHP3050")]
    [InlineData("return 0;static int Bad(out int value=7){value=7;return value;}", "SHP3050")]
    [InlineData("return 0;static int Bad(int first=7,int second)=>first;", "SHP3050")]
    [InlineData("return 0;static int Bad(int value=Mark())=>value;static int Mark()=>7;", "SHP3032")]
    [InlineData("return 0;static int Bad(Leaf value=default)=>0;", "SHP3005")]
    [InlineData("return 0;static T Bad<T>(T value=default)=>value;", "SHP3005")]
    [InlineData("return Read();static int Read<T>(T value=default)where T:unmanaged=>7;", "SHP3038")]
    [InlineData("int local=7;return 0;static int Bad(int value=local)=>value;", "SHP3032")]
    [InlineData("static int Bad(int value=Number)=>value;const int Number=7;return 0;", "SHP3032")]
    [InlineData("static int Bad(int value=Fallback)=>value;int Fallback=7;return 0;", "SHP3032")]
    [InlineData("Func<int> callback=Read;return callback();static int Read(int value=7)=>value;", "SHP3058")]
    [InlineData("return Read();static ref readonly int Read(in int value=7)=>ref value;", "SHP3010")]
    [InlineData("Leaf value=new();return Read(value,value);static int Read(Leaf a,Leaf b,int ignored=7)=>0;", "OWN2001")]
    public void Invalid_defaults_and_omissions_do_not_bypass_checks(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static int Read(int value=Number)=>value;const int Number=7;return Read();")]
    [InlineData("{static int Read(int value=Number)=>value;return Read();}const int Number=7;")]
    [InlineData("static int Read(int value=Fallback)=>value;Put(out int Fallback);return Read();static void Put(out int value){value=7;}")]
    [InlineData("static int Read(int value=Fallback)=>value;int Fallback=7;return Read();")]
    [InlineData("static int Read(int value=Fallback)=>value;static int Fallback()=>7;return Read();")]
    public void Declaration_position_and_shadowing_match_csharp_rejection(string body)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("LocalDefaultsReference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3032");
    }

    [Fact]
    public void Omitted_and_explicit_arguments_share_the_same_generic_function_without_allocation()
    {
        var compilation = FrontendTests.Compile(Source("return Keep(3)+Keep<int>(4,true);static T Keep<T>(T value,bool take=true)=>value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instance = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.TypeArguments.Count != 0);
        Assert.Equal(TypeSymbol.Int, Assert.Single(instance.Symbol.TypeArguments));
        Assert.Equal(2, instance.Symbol.Parameters.Count);
        Assert.DoesNotContain("@sharpest_alloc", compilation.EmitLlvm());
    }
}
