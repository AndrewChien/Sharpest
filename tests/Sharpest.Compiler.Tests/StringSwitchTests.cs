using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringSwitchTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        struct Pair{public string Text;}
        static class Words{public const string A="A", Wide="中";}
        static class Program{
            static string DynamicA(){string text="";text+="A";return text;}
            static string Next(ref int count){count++;return "A";}
            static bool Mark(ref int order,int n){order=order*10+n;return n==2;}
            static bool Replace(ref string text){text="B";return false;}
            static bool Output(out int value){value=7;return true;}
            static string Take(string text)=>text;
            static ref readonly string Select(in string text)=>ref text;
            static int Trap(){int zero=0;return 1/zero;}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["statement", "string text=\"A\"; switch(text){case Words.A:return 7;default:return 0;}", 7, 0];
        yield return ["expression", "string text=\"中\"; return text switch{Words.A=>1,Words.Wide=>7,_=>0};", 7, 0];
        yield return ["single_evaluation", "int count=0; int value=Next(ref count) switch{\"A\"=>7,_=>0}; return value+count;", 8, 0];
        yield return ["borrowed_selector", "string text=DynamicA(); int value=text switch{\"A\"=>7,_=>0}; return text==\"A\"?value:0;", 7, 1];
        yield return ["dynamic_temporary", "return DynamicA() switch{\"A\"=>7,_=>0};", 7, 1];
        yield return ["guard_snapshot", "string text=DynamicA(); int value=text switch{\"A\" when Replace(ref text)=>0,\"B\"=>1,\"A\"=>7,_=>2}; return text==\"B\"?value:0;", 7, 1];
        yield return ["guard_order", "int order=0; int value=\"A\" switch{\"A\" when Mark(ref order,1)=>1,\"A\" when Mark(ref order,2)=>7,_=>0}; return value+order;", 19, 0];
        yield return ["guard_output", "return \"A\" switch{\"A\" when Output(out var value)=>value,_=>0};", 7, 0];
        yield return ["guard_false_wildcard", "return \"A\" switch{_ when false=>0,\"A\"=>7,_=>0};", 7, 0];
        yield return ["logical_or", "return \"中\" switch{\"A\" or Words.Wide=>7,_=>0};", 7, 0];
        yield return ["logical_not", "return \"B\" switch{not(\"A\" or \"中\")=>7,_=>0};", 7, 0];
        yield return ["logical_and", "return \"A\" switch{not \"B\" and \"A\"=>7,_=>0};", 7, 0];
        yield return ["complement_exhaustive", "return \"B\" switch{\"A\"=>0,not \"A\"=>7};", 7, 0];
        yield return ["discard_type", "return \"A\" switch{string _=>7};", 7, 0];
        yield return ["discard_var", "return \"A\" switch{var _=>7};", 7, 0];
        yield return ["type_pattern", "return \"A\" switch{string=>7};", 7, 0];
        yield return ["empty_text", "return \"\" switch{\"\"=>7,_=>0};", 7, 0];
        yield return ["embedded_nul", "return \"A\\0B\" switch{\"A\"=>0,\"A\\0B\"=>7,_=>1};", 7, 0];
        yield return ["unicode", "return \"中😀\" switch{\"中\"=>0,\"中😀\"=>7,_=>1};", 7, 0];
        yield return ["no_normalization", "return \"e\\u0301\" switch{\"é\"=>0,_=>7};", 7, 0];
        yield return ["default_first", "switch(\"B\"){default:return 0;case \"B\":return 7;}", 7, 0];
        yield return ["grouped", "switch(\"B\"){case \"A\":case \"B\":return 7;default:return 0;}", 7, 0];
        yield return ["no_match", "int value=7;switch(\"B\"){case \"A\":value=0;break;}return value;", 7, 0];
        yield return ["empty_switch", "int count=0;switch(Next(ref count)){}return count;", 1, 0];
        yield return ["statement_ends_borrow", "string text=DynamicA();switch(text){case \"A\":Take(text);return 7;default:return 0;}", 7, 1];
        yield return ["statement_mutation", "string text=DynamicA();switch(text){case \"A\":text+=\"B\";break;}return text==\"AB\"?7:0;", 7, 1];
        yield return ["expression_ends_borrow", "string text=DynamicA();string value=text switch{\"A\"=>Take(text),_=>\"B\"};return value==\"A\"?7:0;", 7, 1];
        yield return ["statement_definite_assignment", "int value;switch(\"A\"){case \"A\":value=7;break;default:value=0;break;}return value;", 7, 0];
        yield return ["loop_continue_break", "int value=0;for(int i=0;i<3;i++){switch(i==1?\"skip\":\"A\"){case \"skip\":continue;case \"A\":value+=i;break;}value++;}return value;", 4, 0];
        yield return ["owned_result", "Leaf value=\"A\" switch{\"A\"=>new(){Value=7},_=>new(){Value=0}};return value.Value;", 7, 1];
        yield return ["string_result", "string value=\"A\" switch{\"A\"=>DynamicA(),_=>\"B\"};return value==\"A\"?7:0;", 7, 1];
        yield return ["nested", "return \"A\" switch{\"A\"=>\"B\" switch{\"B\"=>7,_=>0},_=>0};", 7, 0];
        yield return ["field", "Pair value=new(){Text=DynamicA()};int result=value.Text switch{\"A\"=>7,_=>0};return value.Text==\"A\"?result:0;", 7, 1];
        yield return ["array", "string[] values={DynamicA()};return values[0] switch{\"A\"=>7,_=>0};", 7, 2];
        yield return ["generic_owned", "return Match(DynamicA(),new Leaf{Value=7}).Value;", 7, 2];
        yield return ["reference_selector", "string text=DynamicA();return Select(in text) switch{\"A\"=>7,_=>0};", 7, 1];
        yield return ["unselected_result", "return \"A\" switch{\"A\"=>7,_=>Trap()};", 7, 0];
    }

    private const string Helpers = "static T Match<T>(string text,T value)=>text switch{\"A\"=>value,_=>value};";

    [Theory]
    [MemberData(nameof(Values))]
    public void Text_matching_values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body, Helpers);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("return \"A\" switch{\"A\"=>7};", "SHP3021")]
    [InlineData("return \"A\" switch{_ when false=>7};", "SHP3021")]
    [InlineData("return \"A\" switch{_=>7,\"A\"=>0};", "SHP3022")]
    [InlineData("return \"A\" switch{\"A\"=>7,Words.A=>0,_=>1};", "SHP3022")]
    [InlineData("return \"A\" switch{\"A\" and \"B\"=>0,_=>7};", "SHP3022")]
    [InlineData("return \"A\" switch{1=>0,_=>7};", "SHP3020")]
    [InlineData("return \"A\" switch{null=>0,_=>7};", "SHP3020")]
    [InlineData("return \"A\" switch{\"\\ud800\"=>0,_=>7};", "SHP3024")]
    [InlineData("return \"A\" switch{<\"B\"=>0,_=>7};", "SHP3020")]
    [InlineData("return \"A\" switch{var value=>7};", "SHP3020")]
    [InlineData("return \"A\" switch{string value=>7};", "SHP3020")]
    [InlineData("switch(\"A\"){case \"A\":break;case Words.A:break;}return 0;", "SHP3025")]
    [InlineData("switch(\"A\"){case 1:break;}return 0;", "SHP3020")]
    [InlineData("switch(\"A\"){case null:break;}return 0;", "SHP3020")]
    [InlineData("switch(\"A\"){case \"A\":}return 0;", "SHP3026")]
    [InlineData("switch(\"A\"){case \"A\":int value=1;break;}return 0;", "SHP3025")]
    [InlineData("switch(\"A\"){case \"A\" when true:break;}return 0;", "SHP3025")]
    [InlineData("int value;switch(\"A\"){case \"A\":value=7;break;}return value;", "SHP2001")]
    [InlineData("int value;return \"A\" switch{_=>value};", "SHP2001")]
    [InlineData("string text=DynamicA();string moved=text;return text switch{_=>7};", "OWN2001")]
    [InlineData("string text=DynamicA();ref string alias=ref text;int result=text switch{_=>7};return alias==\"A\"?result:0;", "OWN2002")]
    [InlineData("string text=DynamicA();int result=text switch{\"A\" when Output(out var value)=>value,_=>0};return value;", "SHP1002")]
    public void Invalid_patterns_flow_and_ownership_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Classifier_temporaries_follow_statement_and_expression_lifetimes()
    {
        var statement = FrontendTests.Compile(Source("switch(DynamicA()){case \"A\":{Leaf value=new(){Value=7};return value.Value;}default:return 0;}"));
        Assert.True(statement.Success, string.Join("\n", statement.Diagnostics));
        Assert.Equal(["allocate:string#1", "drop:string#1", "allocate:Leaf#2", "drop:Leaf#2"], statement.InterpretWithResources().Events);
        var expression = FrontendTests.Compile(Source("Leaf value=DynamicA() switch{\"A\"=>new(){Value=7},_=>new(){Value=0}};return value.Value;"));
        Assert.True(expression.Success, string.Join("\n", expression.Diagnostics));
        Assert.Equal(["allocate:string#1", "allocate:Leaf#2", "drop:string#1", "drop:Leaf#2"], expression.InterpretWithResources().Events);
    }

    [Fact]
    public void Borrowed_calls_in_selectors_and_results_remain_visible_to_source_checks()
    {
        var compilation = FrontendTests.Compile(Source("return Select(DynamicA()) switch{\"A\"=>7,_=>0};"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
        var escaped = FrontendTests.Compile(Source("return 0;", "static ReadOnlySpan<byte> Bad()=>\"A\" switch{_=>DynamicA().AsBytes()};"));
        Assert.Contains(escaped.Diagnostics, diagnostic => diagnostic.Code is "SHP3010" or "SHP3013");
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "guard_snapshot" or "unicode" or "statement_ends_borrow" or "generic_owned" or "no_normalization" or "empty_text")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_text_matching_preserves_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body, Helpers));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
