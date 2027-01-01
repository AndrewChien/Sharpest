using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableSwitchPatternTests
{
    private static string Source(string body) => """
        using System;
        enum Code:byte{A=7}
        class Leaf{public int Value;}
        static class Limits{public const int Seven=7;}
        static class Program{
            static int? Next(ref int calls,bool present){calls++;return present?7:null;}
            static int Consume(Leaf value)=>value.Value;
            static bool Output(out Leaf value){value=new(){Value=7};return true;}
            static bool Replace(ref int? value){value=8;return false;}
            static bool Observe(in Leaf value)=>value.Value<0;
            static int Main(){
        """ + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["constant", "int? value=7;return value switch{Limits.Seven=>7,null=>0,_=>1};", 7, 0];
        yield return ["null", "int? value=null;return value switch{0=>0,>0=>1,null=>7,_=>2};", 7, 0];
        yield return ["range", "int? value=7;return value switch{>=1 and <=10=>7,null=>0,_=>1};", 7, 0];
        yield return ["full_domain", "int? value=7;return value switch{null=>0,<=0=>1,>0=>7};", 7, 0];
        yield return ["complement", "int? value=null;return value switch{not(>0 or <0)=>7,>0 or <0=>0};", 7, 0];
        yield return ["or_null", "int? value=null;return value switch{null or 7=>7,_=>0};", 7, 0];
        yield return ["narrow_var", "int? value=7;return value switch{>0 and var number=>number,_=>0};", 7, 0];
        yield return ["narrow_or", "int? value=7;return value switch{(<0 or >0) and var number=>number,_=>0};", 7, 0];
        yield return ["nullable_var", "int? value=null;return value switch{(null or >0) and var whole=>whole??7,_=>0};", 7, 0];
        yield return ["not_var", "int? value=7;return value switch{not null and var whole=>whole.Value,null=>0};", 7, 0];
        yield return ["typed_var", "int? value=7;return value switch{int first and var second=>first+second,null=>0};", 14, 0];
        yield return ["capture_guard", "int? value=7;return value switch{>0 and int number when number<10=>number,_=>0};", 7, 0];
        yield return ["snapshot", "int? value=7;int result=value switch{>0 when Replace(ref value)=>0,7=>7,_=>1};return result+value.Value;", 15, 0];
        yield return ["once", "int calls=0;int result=Next(ref calls,true) switch{>0 and var number=>number,_=>0};return result+calls;", 8, 0];
        yield return ["bool_niche", "bool? missing=null,yes=true;int result=missing switch{true=>0,false=>1,null=>3};return result+(yes switch{true=>4,false=>0,null=>0});", 7, 0];
        yield return ["byte_domain", "byte? value=255;return value switch{null=>0,0=>1,>0 and var number=>number-248};", 7, 0];
        yield return ["char", "char? value='中';return value switch{>= '一' and <= '龥' and var ch=>ch=='中'?7:0,_=>1};", 7, 0];
        yield return ["enum", "Code? value=(Code)255;return value switch{Code.A=>0,null=>1,not(Code.A or null) and var whole=>(int)whole.Value-248};", 7, 0];
        yield return ["named_type", "Code? value=Code.A;return value switch{Code and var number=>(int)number,null=>0};", 7, 0];
        yield return ["owned_guard_result", "int? value=7;return value switch{>0 and var number when Output(out var leaf)=>Consume(leaf)+number,_=>0};", 14, 1];
        yield return ["owned_failed_guard", "int? value=7;return value switch{>0 when Output(out var first) && false=>first.Value,7=>new Leaf{Value=7}.Value,_=>0};", 7, 2];
        yield return ["owned_result", "int? value=7;Leaf leaf=value switch{>0 and var number=>new(){Value=number},_=>new(){Value=0}};return leaf.Value;", 7, 1];
        yield return ["owning_narrow", "Leaf? value=new Leaf{Value=7};Leaf moved=value switch{Leaf and var item=>item,null=>new(){Value=0}};return moved.Value;", 7, 1];
        yield return ["owning_whole", "Leaf? value=new Leaf{Value=7};Leaf moved=value switch{not null and var whole=>(Leaf)whole,null=>new(){Value=0}};return moved.Value;", 7, 1];
        yield return ["owning_rejected_guard", "Leaf? value=new Leaf{Value=7};Leaf moved=value switch{Leaf and var item when Observe(in item)=>item,Leaf and var item=>item,null=>new(){Value=0}};return moved.Value;", 7, 1];
        yield return ["lazy", "int zero=0;int? value=null;return value switch{>0=>7/zero,null=>7,_=>0};", 7, 0];
        yield return ["owned_property", "Leaf? value=new Leaf();return value switch{{Value:7}=>7,_=>0};", 0, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Ranges_narrowing_and_transfers_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int? value=7;return value switch{>0=>7,7=>0,_=>1};", "SHP3022")]
    [InlineData("int? value=7;return value switch{null=>0,>0=>7};", "SHP3021")]
    [InlineData("int? value=7;return value switch{null=>0,int number when number>0=>7};", "SHP3021")]
    [InlineData("int? value=7;return value switch{true=>7,_=>0};", "SHP3020")]
    [InlineData("int? value=7;return value switch{byte number=>7,_=>0};", "SHP3029")]
    [InlineData("byte? value=7;return value switch{256=>7,_=>0};", "SHP3020")]
    [InlineData("bool? value=true;return value switch{>false=>7,_=>0};", "SHP3020")]
    [InlineData("int? value=7;return value switch{null and int number=>number,_=>0};", "SHP3022")]
    [InlineData("int? value=7;return value switch{int first or int second=>first,_=>0};", "SHP3020")]
    [InlineData("int? value=7;return value switch{int number=>number,null=>number};", "SHP1002")]
    public void Coverage_types_and_arm_scope_are_checked(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidNullableSwitch", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning);
        Reject(source, code);
    }

    [Theory]
    [InlineData("Leaf? value=new Leaf{Value=7};return value switch{Leaf item and var other=>7,null=>0};", "SHP3023")]
    [InlineData("Leaf? value=new Leaf{Value=7};return value switch{Leaf and var item when Consume(item)>0=>7,_=>0};", "OWN2006")]
    [InlineData("Leaf? value=new Leaf{Value=7};return value switch{Leaf and var item when (item.Value=8)>0=>7,_=>0};", "SHP3006")]
    [InlineData("Leaf? value=new Leaf{Value=7};int result=value switch{not null=>7,null=>0};return value is null?0:result;", "OWN2001")]
    [InlineData("Code? value=Code.A;return value switch{>Code.A=>7,_=>0};", "SHP3020")]
    public void Owning_guard_permissions_and_remaining_boundaries_are_checked(string body, string code) => Reject(Source(body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Null_state_requires_coverage_even_when_csharp_omits_the_warning()
    {
        var source = Source("int? value=7;return value switch{<0=>0,>=0=>7};");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Reject(source, "SHP3021");
    }

    [Fact]
    public void Failed_guard_owner_drops_before_the_selected_result_is_constructed()
    {
        var row = Values().Single(row => (string)row[0] == "owned_failed_guard");
        var compilation = FrontendTests.Compile(Source((string)row[1]));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "bool_niche" or "narrow_var" or "owning_rejected_guard")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_ranges_and_ownership_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
