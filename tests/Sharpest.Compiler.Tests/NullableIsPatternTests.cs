using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableIsPatternTests
{
    private static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        enum Code:byte{A=7}
        struct Pair{public int X;public int Y;}
        class Leaf{public int Value;}
        class Holder{public int? Value;}
        static class Limits{public const int Seven=7;}
        static class Program{
            static int? Pick()=>7;
            static int? Next(ref int calls,bool present){calls++;return present?7:null;}
            static Leaf? Make(){return new Leaf{Value=7};}
            static ref readonly int? Select(in int? value)=>ref value;
            static int Take(Leaf? value)=>value is null?0:7;
            static bool Output(out Leaf value){value=new(){Value=7};return true;}
            static int Main(){
        """ + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["constant", "int? value=7;return value is 7?7:0;", 7, 0];
        yield return ["constant_null", "int? value=null;return value is 0?0:7;", 7, 0];
        yield return ["named", "int? value=7;return value is Limits.Seven && value is global::Limits.Seven?7:0;", 7, 0];
        yield return ["relational", "int? value=7;return value is >0 and <10?7:0;", 7, 0];
        yield return ["null_complement", "int? value=null;return value is not >0 && value is null or 7 && !(value is not null and <=0)?7:0;", 7, 0];
        yield return ["nullable_type", "int? value=7;return value is int && !(value is byte) && value is (int)?7:0;", 7, 0];
        yield return ["type_null", "int? value=null;return value is int?0:7;", 7, 0];
        yield return ["type_capture", "int? value=7;if(value is int number)return number;return 0;", 7, 0];
        yield return ["capture_null", "int? value=null;return value is int number?number:7;", 7, 0];
        yield return ["empty_capture", "int? value=7;return value is {} number?number:0;", 7, 0];
        yield return ["range_capture", "int? value=7;return value is >=1 and <=10 and int number?number:0;", 7, 0];
        yield return ["range_var", "int? value=7;return value is >0 and var number?number:0;", 7, 0];
        yield return ["or_narrowed", "int? value=7;return value is (>0 or <0) and var number?number:0;", 7, 0];
        yield return ["or_nullable", "int? value=null;return value is (null or >0) and var whole?(whole??7):0;", 7, 0];
        yield return ["not_narrowed", "int? value=7;return value is not null and var whole?whole.Value:0;", 7, 0];
        yield return ["typed_then_var", "int? value=7;return value is int first and var second?first+second:0;", 14, 0];
        yield return ["two_bindings", "int? value=7;return value is int first and int second?first+second:0;", 14, 0];
        yield return ["whole_nonnull", "int? value=7;bool found=value is var whole;return found?whole.Value:0;", 7, 0];
        yield return ["whole_null", "int? value=null;if(value is var whole){}return whole is null?7:0;", 7, 0];
        yield return ["negated_capture", "int? value=7;if(value is not (int number and >0))return 0;return number;", 7, 0];
        yield return ["short_circuit", "int? value=7;if(!(value is >0 and int number) || number<0)return 0;return number;", 7, 0];
        yield return ["snapshot", "int? value=7;return value is int number && (value=8).Value==8?number+value.Value:0;", 15, 0];
        yield return ["once", "int calls=0;bool found=Next(ref calls,true) is int number && number==7;return found?calls+6:0;", 7, 0];
        yield return ["once_null", "int calls=0;bool found=Next(ref calls,false) is not (>0 or <0);return found?calls+6:0;", 7, 0];
        yield return ["small_types", "byte? small=7;char? ch='A';bool? yes=true;Code? code=Code.A;return small is >0 and byte number && ch is >= 'A' and <= 'Z' && yes is true && code is Code.A?number:0;", 7, 0];
        yield return ["bool_niche", "bool? missing=null,yes=true,no=false;return missing is not false and not true && yes is bool flag && flag && no is false?7:0;", 7, 0];
        yield return ["enum_domain", "Code? code=(Code)255;return code is not(Code.A or 0) && code is Code captured?(int)captured-248:0;", 7, 0];
        yield return ["copy_struct", "Pair? value=new Pair{X=3,Y=4};if(value is Pair pair){pair.X=9;return value.Value.X+value.Value.Y;}return 0;", 7, 0];
        yield return ["copy_struct_whole", "Pair? value=new Pair{X=3,Y=4};if(value is var whole && whole is {} pair)return pair.X+pair.Y;return 0;", 7, 0];
        yield return ["field", "Holder holder=new(){Value=7};return holder.Value is int number?number:0;", 7, 1];
        yield return ["array", "int?[] values={null,7};int index=0;bool absent=values[index++] is null;return absent && values[index++] is int number?number:0;", 7, 1];
        yield return ["foreach", "int?[] values={null,3,4};int total=0;foreach(var value in values){if(value is int number)total+=number;}return total;", 7, 1];
        yield return ["loop", "int? value=0;int total=0;while(value is int number && number<3){total+=number;value=number+1;}return total;", 3, 0];
        yield return ["guard", "return 7 switch{7 when Pick() is >0 and int number=>number,_=>0};", 7, 0];
        yield return ["conditional_ref", "int other=0;ref int alias=ref(Pick() is int number?ref number:ref other);return alias;", 7, 0];
        yield return ["borrowed", "int? value=7;return Select(in value) is int number?number:0;", 7, 0];
        yield return ["owned_query", "Leaf? value=Make();bool present=value is Leaf && value is not null;int result=Take(value);return present?result:0;", 7, 1];
        yield return ["owned_discard", "Leaf? value=Make();return value is Leaf _ && value is var _ && value is {}?7:0;", 7, 1];
        yield return ["named_type_discard", "Leaf? value=Make();return value is (Leaf and var _) && value is not null?7:0;", 7, 1];
        yield return ["temporary_true", "if(Make() is Leaf && Pick() is int number){Leaf next=new(){Value=number};return next.Value;}return 0;", 7, 2];
        yield return ["temporary_false", "if(Make() is null && Pick() is int number)return number;Leaf next=new(){Value=7};return next.Value;", 7, 2];
        yield return ["owned_short_circuit", "int? value=null;if(value is int number && Output(out var leaf))return leaf.Value+number;return 7;", 7, 0];
        yield return ["owned_output", "if(Pick() is int number && Output(out var leaf))return leaf.Value+number;return 0;", 14, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Patterns_captures_and_resources_match_csharp(string name, string body, int expected, int allocations)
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
    [InlineData("int? value=7;bool found=value is int number;return number;", "SHP2001")]
    [InlineData("int? value=null;if(value is int number)return 0;return number;", "SHP2001")]
    [InlineData("int? value=7;while(value is int number){break;}return number;", "SHP1002")]
    [InlineData("int? value=7;int number=0;return value is int number?number:0;", "SHP1003")]
    [InlineData("int? value=7;return value is byte number?number:0;", "SHP3029")]
    [InlineData("int? value=7;return value is true?7:0;", "SHP3020")]
    [InlineData("byte? value=7;return value is 256?7:0;", "SHP3020")]
    [InlineData("bool? value=true;return value is >false?7:0;", "SHP3020")]
    [InlineData("int? value=7;return value is int first or int second?first:0;", "SHP3020")]
    [InlineData("int? value=7;return value is null and int number?number:0;", "SHP3022")]
    public void Invalid_csharp_patterns_and_flow_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidNullableIs", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (code == "SHP2001") Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0165");
        Reject(source, code);
    }

    [Theory]
    [InlineData("Leaf? value=Make();return value is Leaf captured?7:0;", "SHP3029")]
    [InlineData("Leaf? value=Make();return value is var captured?7:0;", "SHP3029")]
    [InlineData("Leaf? value=Make();return value is {Value:7} captured?7:0;", "SHP3029")]
    [InlineData("Code? value=Code.A;return value is >Code.A?7:0;", "SHP3020")]
    [InlineData("int? value;return value is var whole?7:0;", "SHP2001")]
    [InlineData("Leaf? value=Make();Leaf? moved=value;return value is null?0:7;", "OWN2001")]
    [InlineData("int? value=7;ref int? alias=ref value;bool found=value is int number;return found?alias.Value:0;", "OWN2002")]
    [InlineData("return Select(7) is int number?number:0;", "SHP3010")]
    public void Unsupported_captures_and_unsafe_sources_are_rejected(string body, string code) => Reject(Source(body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Owned_query_temporaries_end_before_either_branch_body()
    {
        foreach (var name in new[] { "temporary_true", "temporary_false" })
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
        }
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "bool_niche" or "range_capture" or "temporary_false" or "whole_null")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_patterns_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
