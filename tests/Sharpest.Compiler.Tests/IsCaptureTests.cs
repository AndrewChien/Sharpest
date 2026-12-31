using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IsCaptureTests
{
    private static string Source(string body) => """
        using System;
        enum Code:byte{A=7}
        class Leaf{public int Value;}
        static class Program{
            static int Pick()=>7;
            static string Dynamic(){string text="";text+="A";return text;}
            static int Length(in string text)=>text=="A"?1:0;
            static ref readonly int Select(in int value)=>ref value;
            static bool Output(out Leaf value){value=new(){Value=7};return true;}
            static int Main(){
        """ + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["typed", "int value=7;return value is int number?number:0;", 7, 0];
        yield return ["var", "return Pick() is var number?number:0;", 7, 0];
        yield return ["irrefutable_after", "if(Pick() is int number){}return number;", 7, 0];
        yield return ["small_types", "byte value=7;bool yes=true;char letter='A';Code code=Code.A;bool found=value is byte n && yes is bool flag && letter is char ch && code is Code tag;return n==7 && found?7:0;", 7, 0];
        yield return ["range", "return Pick() is >=1 and <10 and var number?number:0;", 7, 0];
        yield return ["two_bindings", "return Pick() is (>0 or <-5) and var first and int second?first+second:0;", 14, 0];
        yield return ["and_right", "if(Pick() is >0 and var number && number==7)return number;return 0;", 7, 0];
        yield return ["or_right", "if(!(Pick() is >0 and var number) || number!=7)return 0;return number;", 7, 0];
        yield return ["negated_pattern", "if(Pick() is not (>0 and int number))return 0;return number;", 7, 0];
        yield return ["negated_else", "if(Pick() is not (>0 and int number))return 0;else return number;", 7, 0];
        yield return ["snapshot", "int value=7;return value is int number && ++value>0?number+value:0;", 15, 0];
        yield return ["equal_true", "if((Pick() is >0 and var number)==true)return number;return 0;", 7, 0];
        yield return ["false_not_equal", "return false!=(Pick() is >0 and var number)?number:0;", 7, 0];
        yield return ["conditional_bool", "if(true?(Pick() is >0 and var number):false)return number;return 0;", 7, 0];
        yield return ["while", "int value=0,total=0;while(value++ is <3 and var number){total+=number;}return total;", 3, 0];
        yield return ["for", "int total=0;for(int i=0;i is var number && number<3;i=number+1){total+=number;}return total;", 3, 0];
        yield return ["do", "int value=0;do{value++;}while(value is var number && number<3);return value;", 3, 0];
        yield return ["foreach", "int total=0;foreach(int value in new[]{3,4}){if(value is var number)total+=number;}return total;", 7, 1];
        yield return ["statement_guard", "switch(7){case 7 when Pick() is >0 and var number:return number;default:return 0;}", 7, 0];
        yield return ["expression_guard", "return 7 switch{7 when Pick() is >0 and var number=>number,_=>0};", 7, 0];
        yield return ["variant_guard", "int? value=7;return value switch{int item when item is >0 and var number=>number,_=>0};", 7, 0];
        yield return ["owned_choice", "Leaf value=Pick() is >0 and var number?new(){Value=number}:new(){Value=0};return value.Value;", 7, 1];
        yield return ["owned_output", "if(Pick() is >0 and var number && Output(out var value))return value.Value+number;return 0;", 14, 1];
        yield return ["temporary_true", "if(Length(Dynamic()) is >0 and var number && number==1){Leaf value=new(){Value=7};return value.Value;}return 0;", 7, 2];
        yield return ["temporary_false", "if(Length(Dynamic()) is >2 and var number)return number;Leaf value=new(){Value=7};return value.Value;", 7, 2];
        yield return ["temporary_skipped", "if(false && Length(Dynamic()) is var number)return number;return 7;", 7, 0];
        yield return ["borrowed_input", "int value=7;return Select(in value) is >0 and var number?number:0;", 7, 0];
        yield return ["conditional_ref", "int other=0;ref int alias=ref(Pick() is >0 and var number?ref number:ref other);return alias;", 7, 0];
        yield return ["conditional_ref_false", "int other=7;ref int alias=ref(Pick()*0 is >0 and var number?ref number:ref other);return alias;", 7, 0];
        yield return ["conditional_ref_nested", "int other=0;ref int alias=ref(Pick() is >0 and var number?ref(Pick()==7?ref number:ref other):ref other);{int unused=0;}return alias;", 7, 0];
        yield return ["conditional_view", "Span<int> values=stackalloc int[7];Span<int> chosen=Pick() is >0 and var number?values[..number]:values[..0];return chosen.Length;", 7, 0];
        yield return ["sibling_scopes", "{if(Pick() is var number){}}{if(Pick() is var number)return number;}return 0;", 7, 0];
        yield return ["loop_scope", "while(Pick() is var number){break;}{if(Pick() is var number)return number;}return 0;", 7, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Captures_flow_and_resources_match_csharp(string name, string body, int expected, int allocations)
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
    [InlineData("bool found=Pick() is >0 and var number;return number;", "SHP2001")]
    [InlineData("bool found=Pick() is var number and >0;return number;", "SHP2001")]
    [InlineData("if(false && Pick() is var number){}return number;", "SHP2001")]
    [InlineData("if(Pick() is >0 and var number || Pick()>0)return number;return 0;", "SHP2001")]
    [InlineData("if(Pick() is >0 and var number)return 0;return number;", "SHP2001")]
    [InlineData("bool found=Pick() is >0 and var number;if(found)return number;return 0;", "SHP2001")]
    [InlineData("while(Pick() is var number){break;}return number;", "SHP1002")]
    [InlineData("if(Pick() is var number){}int number=0;return number;", "SHP1003")]
    [InlineData("int number=0;return Pick() is var number?number:0;", "SHP1003")]
    [InlineData("return Pick() is (int first or int second)?first:0;", "SHP3020")]
    [InlineData("int value=7;return value is byte number?number:0;", "SHP3020")]
    [InlineData("int other;ref int alias=ref(Pick() is >0 and var number?ref number:ref other);return alias;", "SHP2001")]
    public void Invalid_assignment_and_declaration_spaces_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidIsCapture", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (code == "SHP2001") Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0165");
        Reject(source, code);
    }

    [Theory]
    [InlineData("return Dynamic() is string captured?7:0;", "SHP3020")]
    [InlineData("int? value=7;return value is int number?number:0;", "SHP3029")]
    [InlineData("switch(7){case 7:if(Pick() is var number)return number;break;}return 0;", "SHP3025")]
    public void Owning_nullable_and_bare_switch_boundaries_remain_explicit(string body, string code) => Reject(Source(body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Expression_constructor_declares_capture_storage()
    {
        const string source = """
            class Holder{
                public int Value;
                public Holder(int input)=>Value=input is >0 and var number?number:0;
            }
            static class Program{static int Main()=>new Holder(7).Value;}
            """;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    [Fact]
    public void Both_condition_outcomes_release_temporaries_before_entering_the_body()
    {
        foreach (var name in new[] { "temporary_true", "temporary_false" })
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(["allocate:string#1", "drop:string#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
        }
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "or_right" or "temporary_true" or "statement_guard" or "conditional_ref")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_captures_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
