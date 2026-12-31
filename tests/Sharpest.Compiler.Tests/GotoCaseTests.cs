using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GotoCaseTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        enum Code:byte{A=1,Alias=1,B=2}
        class Leaf{public int Value;}
        static class Words{public const string A="A",B="B";}
        static class Program{
            static int Next(ref int count){count++;return 1;}
            static int Choose()=>1;
            static int Take(Leaf value)=>value.Value;
            static string NextText(ref int count){count++;string text="";text+="A";return text;}
            static T Forward<T>(int mode,T value){switch(mode){case 1:goto default;default:return value;}}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["forward", "int value=0;switch(1){case 1:value=3;goto case 2;case 2:return value+4;}return 0;", 7, 0];
        yield return ["backward", "int value=0;switch(2){case 1:return value+4;case 2:value=3;goto case 1;}return 0;", 7, 0];
        yield return ["default_first", "switch(1){default:return 7;case 1:goto default;}", 7, 0];
        yield return ["from_default", "int value=0;switch(9){default:value=3;goto case 1;case 1:return value+4;}", 7, 0];
        yield return ["grouped", "switch(1){case 1:goto case 3;case 2:case 3:return 7;}return 0;", 7, 0];
        yield return ["grouped_default", "int count=0;switch(9){case 1:default:count++;if(count<2)goto case 1;return count;}", 2, 0];
        yield return ["single_selector", "int count=0;switch(Next(ref count)){case 1:count+=2;goto case 2;case 2:return count+4;}return 0;", 7, 0];
        yield return ["self_cycle", "int count=0;switch(1){case 1:count++;if(count<3)goto case 1;return count;}return 0;", 3, 0];
        yield return ["reentered_local", "int count=0;switch(1){case 1:{Leaf value=new(){Value=1};count+=value.Value;if(count<3)goto case 1;break;}}return count;", 3, 3];
        yield return ["local_constant", "switch(1){case 1:{const int Target=2;goto case Target;}case 2:return 7;}return 0;", 7, 0];
        yield return ["min_max", "switch(int.MinValue){case int.MinValue:goto case int.MaxValue;case int.MaxValue:return 7;}return 0;", 7, 0];
        yield return ["byte", "switch((byte)1){case 1:goto case 255;case 255:return 7;}return 0;", 7, 0];
        yield return ["char", "switch('A'){case 'A':goto case '\\ud800';case '\\ud800':return 7;}return 0;", 7, 0];
        yield return ["bool", "switch(true){case true:goto case false;case false:return 7;}", 7, 0];
        yield return ["enum_alias", "switch(Code.B){case Code.B:goto case Code.Alias;case Code.A:return 7;}return 0;", 7, 0];
        yield return ["string_mutation", "int count=0;string text=NextText(ref count);switch(text){case Words.A:text=\"C\";goto case Words.B;case Words.B:return count==1 && text==\"C\"?7:0;}return 0;", 7, 1];
        yield return ["string_constant", "switch(\"A\"){case \"A\":goto case \"\"+Words.B;case \"B\":return 7;}return 0;", 7, 0];
        yield return ["string_empty_nul_unicode", "switch(\"\"){case \"\":goto case \"A\\0中😀\";case \"A\\0中😀\":return 7;}return 0;", 7, 0];
        yield return ["nested_switch", "int value=0;switch(1){case 1:switch(2){case 2:goto default;default:value=3;break;}goto case 3;case 3:return value+4;}return 0;", 7, 0];
        yield return ["while_exit", "switch(1){case 1:while(true){goto default;}default:return 7;}", 7, 0];
        yield return ["do_exit", "int count=0;switch(1){case 1:do{count++;goto default;}while(Next(ref count)>0);default:return count+6;}", 7, 0];
        yield return ["for_exit", "int value=0;switch(1){case 1:for(Leaf item=new(){Value=3};true;value=99){value=item.Value;goto default;}default:return value+4;}", 7, 1];
        yield return ["outer_continue", "int count=0;for(int i=0;i<3;i++){switch(i){case 0:goto default;default:count++;continue;}count=99;}return count;", 3, 0];
        yield return ["borrowed_foreach", "Leaf[] values={new(){Value=3},new(){Value=4}};int result=0;switch(0){case 0:foreach(Leaf value in values){result=value.Value;goto default;}break;default:values[0].Value+=4;return result+values[0].Value;}return 0;", 10, 3];
        yield return ["definite_assignment", "int value;switch(Choose()){case 1:goto case 2;case 2:value=7;break;default:value=7;break;}return value;", 7, 0];
        yield return ["generic_owner", "return Forward(1,new Leaf{Value=7}).Value;", 7, 1];
        yield return ["reference_return", "int value=7;ref int alias=ref Find(ref value);return alias;", 7, 0];
    }

    private const string Helpers = "static ref int Find(ref int value){switch(1){case 1:goto default;default:return ref value;}}";

    [Theory]
    [MemberData(nameof(Values))]
    public void Transfers_match_csharp_and_preserve_resources(string name, string body, int expected, int allocations)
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
    [InlineData("goto case 1;return 0;", "SHP1005")]
    [InlineData("goto default;return 0;", "SHP1005")]
    [InlineData("switch(1){case 1:goto case 2;}return 0;", "SHP3025")]
    [InlineData("switch(1){case 1:goto default;}return 0;", "SHP3025")]
    [InlineData("switch(1){case 1:goto case true;}return 0;", "SHP3020")]
    [InlineData("int label=2;switch(1){case 1:goto case label;case 2:return 7;}return 0;", "SHP3020")]
    [InlineData("switch((byte)1){case 1:goto case 256;}return 0;", "SHP3020")]
    [InlineData("switch(1){case 1:switch(2){case 2:goto case 1;}break;}return 0;", "SHP3025")]
    [InlineData("switch(\"A\"){case \"A\":goto case \"B\";}return 0;", "SHP3025")]
    [InlineData("switch(\"A\"){case \"A\":goto case 7;}return 0;", "SHP3020")]
    [InlineData("string label=\"B\";switch(\"A\"){case \"A\":goto case label;case \"B\":return 7;}return 0;", "SHP3020")]
    [InlineData("int value;switch(Choose()){case 1:value=7;goto case 2;case 2:return value;}return 0;", "SHP2001")]
    public void Invalid_targets_constants_and_initialization_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidGoto", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        AssertRejected(source, code);
    }

    [Theory]
    [InlineData("switch(\"A\"){case \"A\":goto case null;}return 0;", "SHP3020")]
    [InlineData("switch(\"A\"){case \"A\":goto case \"\\ud800\";}return 0;", "SHP3024")]
    [InlineData("switch(\"é\"){case \"é\":goto case \"e\\u0301\";}return 0;", "SHP3025")]
    [InlineData("Leaf value=new();switch(Choose()){case 1:Take(value);goto default;default:return value.Value;}", "OWN2001")]
    [InlineData("Leaf value=new();int count=0;switch(1){case 1:Take(value);count++;if(count<2)goto case 1;break;}return count;", "OWN2001")]
    public void String_and_ownership_boundaries_remain_checked(string body, string code) => AssertRejected(Source(body), code);

    private static void AssertRejected(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Jump_drops_the_old_section_before_entering_the_target()
    {
        var compilation = FrontendTests.Compile(Source("switch(1){case 1:{Leaf first=new(){Value=3};goto default;}default:{Leaf second=new(){Value=7};return second.Value;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
    }

    private const string ConsumingLoop = "Leaf[] values={new(){Value=3},new(){Value=4}};switch(0){case 0:foreach(Leaf value in values.IntoIter()){Leaf temporary=new(){Value=value.Value};goto default;}break;default:return 7;}return 0;";

    [Fact]
    public void Jump_releases_the_consuming_iterator_current_and_remaining_values()
    {
        var compilation = FrontendTests.Compile(Source(ConsumingLoop));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(4, result.DropCount);
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "reentered_local" or "string_mutation" or "borrowed_foreach")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_transfers_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        await CheckNative(name, body, expected, optimize);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Native_consuming_iteration_cleans_the_abandoned_loop(bool optimize) => CheckNative("consume", ConsumingLoop, 7, optimize);

    private static async Task CheckNative(string name, string body, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(Source(body, Helpers));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
