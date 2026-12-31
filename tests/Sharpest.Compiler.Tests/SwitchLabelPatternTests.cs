using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchLabelPatternTests
{
    private static string Source(string body) => """
        using System;
        enum Code:byte{A=1,B=2}
        class Leaf{public int Value;}
        static class Program{
            static int Next(ref int count){count++;return 7;}
            static bool Mark(ref int count,int number){count=count*10+number;return number==2;}
            static bool Replace(ref string text){text="B";return false;}
            static string Dynamic(){string text="";text+="A";return text;}
            static bool Consume(string text)=>false;
            static bool ConsumeLeaf(Leaf value)=>false;
            static bool Output(out int value){value=7;return true;}
            static bool Make(out Leaf value,bool result){value=new(){Value=7};return result;}
            static ref readonly string Select(in string text)=>ref text;
            static int Pick()=>1;
            static int Main(){
        """ + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["range", "switch(7){case >=0 and <10:return 7;}return 0;", 7, 0];
        yield return ["logical", "switch(7){case not(0 or 1) and >=0:return 7;default:return 0;}", 7, 0];
        yield return ["capture", "switch(7){case int number when number>0:return number;default:return 0;}", 7, 0];
        yield return ["var_capture", "switch(7){case var number:return number;}", 7, 0];
        yield return ["same_name_sections", "switch(7){case int number when number<0:return 0;case int number:return number;}", 7, 0];
        yield return ["capture_snapshot", "int value=7;switch(value){case var number when ++number<0:return 0;case var original:return original+value;}", 14, 0];
        yield return ["once", "int count=0;switch(Next(ref count)){case 7 when false:return 0;case var number:return number+count;}", 8, 0];
        yield return ["guard_order", "int count=0;switch(7){case 7 when Mark(ref count,1):return 0;case 7 when Mark(ref count,2):return count;default:return 0;}", 12, 0];
        yield return ["default_first", "switch(7){default:return 0;case 7 when true:return 7;}", 7, 0];
        yield return ["false_default", "switch(7){case 7 when false:return 0;default:return 7;}", 7, 0];
        yield return ["exhaustive_bool", "int value;switch(true){case true when true:value=7;break;case false:value=0;break;}return value;", 7, 0];
        yield return ["byte_char_enum", "byte value=7;switch(value){case byte number when number==7:switch('中'){case >= '一' and <= '龥':switch(Code.A){case Code.A or Code.B:return number;default:return 0;}default:return 0;}default:return 0;}", 7, 0];
        yield return ["out_int", "switch(7){case 7 when Output(out var number):return number;default:return 0;}", 7, 0];
        yield return ["out_names", "switch(7){case 7 when Output(out var number) && false:return 0;case 7 when Output(out var number):return number;default:return 0;}", 7, 0];
        yield return ["out_owned", "switch(7){case 7 when Make(out var value,true):return value.Value;default:return 0;}", 7, 1];
        yield return ["out_existing", "Leaf value=new();switch(7){case 7 when Make(out value,true):goto default;default:return value.Value;}", 7, 2];
        yield return ["guard_existing", "int value=0;switch(7){case int number when Output(out value) && false:case int other:return value;}", 7, 0];
        yield return ["out_false_owned", "switch(7){case 7 when Make(out var value,false):return 0;default:{Leaf next=new(){Value=7};return next.Value;}}", 7, 2];
        yield return ["grouped_guards", "int count=0;switch(7){case 7 when Mark(ref count,1):case 7 when Mark(ref count,2):return count;default:return 0;}", 12, 0];
        yield return ["grouped_owned", "switch(7){case 7 when Make(out var first,false):case 7 when Make(out var second,true):return 7;default:return 0;}", 7, 2];
        yield return ["string_logical", "switch(\"A\"){case \"A\" or \"B\" when true:return 7;default:return 0;}", 7, 0];
        yield return ["string_snapshot", "string text=Dynamic();switch(text){case \"A\" when Replace(ref text):return 0;case \"B\":return 1;case \"A\":return text==\"B\"?7:0;default:return 2;}", 7, 1];
        yield return ["string_consumed", "string text=Dynamic();switch(text){case \"A\" when Consume(text):return 0;case \"A\":return 7;default:return 1;}", 7, 1];
        yield return ["string_complement", "switch(\"C\"){case \"A\" or \"B\":return 0;case not(\"A\" or \"B\"):return 7;}", 7, 0];
        yield return ["guard_nested_expression", "switch(7){case 7 when (\"A\" switch{\"A\"=>true,_=>false}):return 7;default:return 0;}", 7, 0];
        yield return ["goto_entry", "switch(1){case 1:goto case 2;case 2:case 3 when Output(out var number):number=7;return number;default:return 0;}", 7, 0];
        yield return ["goto_owned", "switch(7){case 7 when Make(out var value,true):goto default;default:{Leaf next=new(){Value=7};return next.Value;}}", 7, 2];
        yield return ["goto_bypasses_guard", "int count=0;switch(1){case 1:goto case 2;case 2:case 3 when Mark(ref count,1):return count+7;}return 0;", 7, 0];
        yield return ["loop_continue", "int count=0;for(int i=0;i<3;i++){switch(i){case var number when number<2:count+=number;continue;default:count+=2;break;}}return count;", 3, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Labels_guards_and_resources_match_csharp(string name, string body, int expected, int allocations)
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
    [InlineData("switch(7){case var number:return 7;case 7:return 0;}", "SHP3022")]
    [InlineData("switch(7){case >0:break;case 7:break;}return 0;", "SHP3022")]
    [InlineData("switch(7){case not var number:break;}return 0;", "SHP3020")]
    [InlineData("switch(7){case 7 when 1:break;}return 0;", "SHP1004")]
    [InlineData("switch(7){case var number:break;}return number;", "SHP1002")]
    [InlineData("switch(7){case 7 when Output(out var number):break;}return number;", "SHP1002")]
    [InlineData("switch(Pick()){case int first when first>0:case int second:return first;}", "SHP2001")]
    [InlineData("switch(Pick()){case int first when Output(out var number):case int second when number==7:return 7;default:return 0;}", "SHP2001")]
    [InlineData("int value;switch(Pick()){case int first when Output(out value):case int second:return value;}", "SHP2001")]
    [InlineData("int value;switch(Pick()){case int first when Output(out value):return 0;default:return value;}", "SHP2001")]
    [InlineData("int value;switch(Pick()){case int first when Output(out value):break;}return value;", "SHP2001")]
    [InlineData("switch(1){case 1:goto case 2;case 2 when true:return 7;}return 0;", "SHP3025")]
    [InlineData("int value;switch(true){case true when Output(out var number):value=7;break;case false:value=0;break;}return value;", "SHP2001")]
    public void Invalid_scope_coverage_and_flow_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidSwitchLabel", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (code == "SHP2001") Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0165");
        Reject(source, code);
    }

    [Theory]
    [InlineData("string text=Dynamic();switch(text){case string captured:return 7;}return 0;", "SHP3020")]
    [InlineData("switch(\"A\"){case <\"B\":return 7;}return 0;", "SHP3020")]
    [InlineData("switch(7){case 7 when Select(Dynamic())==\"A\":return 7;default:return 0;}", "SHP3010")]
    [InlineData("Leaf value=new();switch(7){case 7 when ConsumeLeaf(value):return 0;default:return value.Value;}", "OWN2001")]
    public void Unsupported_patterns_and_guard_borrow_sources_are_checked(string body, string code) => Reject(Source(body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Rejected_or_abandoned_section_releases_guard_outputs_before_the_next_body()
    {
        foreach (var name in new[] { "out_false_owned", "goto_owned" })
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
        }
        var grouped = Values().Single(row => (string)row[0] == "grouped_owned");
        var compilationGrouped = FrontendTests.Compile(Source((string)grouped[1]));
        Assert.True(compilationGrouped.Success, string.Join("\n", compilationGrouped.Diagnostics));
        Assert.Equal(["allocate:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Leaf#1"], compilationGrouped.InterpretWithResources().Events);
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "same_name_sections" or "string_consumed" or "guard_nested_expression" or "goto_owned" or "grouped_owned")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_dispatch_preserves_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
