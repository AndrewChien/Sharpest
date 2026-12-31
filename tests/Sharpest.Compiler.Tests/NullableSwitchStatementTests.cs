using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableSwitchStatementTests
{
    private static string Source(string body) => """
        using System;
        enum Code:byte{A=7}
        class Leaf{public int Value;}
        static class Limits{public const int Seven=7;}
        static class Program{
            static int? Next(ref int count){count++;return 7;}
            static int? Pick()=>7;
            static Leaf? Make()=>new Leaf{Value=7};
            static bool Replace(ref int? value){value=8;return false;}
            static bool Observe(in Leaf value)=>value.Value<0;
            static bool Consume(Leaf value)=>false;
            static bool Output(out Leaf value){value=new(){Value=7};return false;}
            static bool Number(out int value){value=7;return false;}
            static int Take(ref Leaf? value){switch(value){case Leaf item:value=null;return item.Value;case null:value=null;return 0;}}
            static int Main(){
        """ + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["null", "int? value=null;switch(value){case 0:return 0;case null:return 7;}return 1;", 7, 0];
        yield return ["constant", "int? value=7;switch(value){case Limits.Seven:return 7;case null:return 0;}return 1;", 7, 0];
        yield return ["range", "int? value=7;switch(value){case >=1 and <=10 and var number:return number;default:return 0;}", 7, 0];
        yield return ["null_complement", "int? value=null;switch(value){case not(>0 or <0):return 7;default:return 0;}", 7, 0];
        yield return ["narrow_or", "int? value=7;switch(value){case (<0 or >0) and var number:return number;default:return 0;}", 7, 0];
        yield return ["nullable_var", "int? value=null;switch(value){case (null or >0) and var whole:return whole??7;default:return 0;}", 7, 0];
        yield return ["not_var", "int? value=7;switch(value){case not null and var whole:return whole.Value;case null:return 0;}return 1;", 7, 0];
        yield return ["empty_property", "int? value=7;switch(value){case {} number:return number;case null:return 0;}return 1;", 7, 0];
        yield return ["capture_guard", "int? value=7;switch(value){case int number when number<0:return 0;case int number when number==7:return number;default:return 1;}", 7, 0];
        yield return ["snapshot", "int? value=7;switch(value){case >0 when Replace(ref value):return 0;case 8:return 1;case 7:return value.Value+7;default:return 2;}", 15, 0];
        yield return ["capture_snapshot", "int? value=7;switch(value){case int number when ++number<0:return 0;case var original:return original.Value+value.Value;}", 14, 0];
        yield return ["once", "int count=0;switch(Next(ref count)){case 7 when false:return 0;case int number:return number+count;default:return 1;}", 8, 0];
        yield return ["empty", "int count=0;switch(Next(ref count)){}return count+6;", 7, 0];
        yield return ["no_match", "int? value=null;switch(value){case >0:return 0;}return 7;", 7, 0];
        yield return ["default_first", "int? value=7;switch(value){default:return 0;case 7:return 7;}", 7, 0];
        yield return ["grouped", "int? value=null;switch(value){case null:case 7:return 7;default:return 0;}", 7, 0];
        yield return ["full_int", "int result;int? value=null;switch(value){case null:result=7;break;case <0:result=0;break;case >=0:result=1;break;}return result;", 7, 0];
        yield return ["bool_niche", "int result;bool? value=null;switch(value){case true:result=0;break;case false:result=1;break;case null:result=7;break;}return result;", 7, 0];
        yield return ["byte", "byte? value=255;switch(value){case >0 and var number:return number-248;default:return 0;}", 7, 0];
        yield return ["char", "char? value='中';switch(value){case >= '一' and <= '龥' and var ch:return ch=='中'?7:0;default:return 1;}", 7, 0];
        yield return ["enum", "Code? value=(Code)255;switch(value){case Code.A:return 0;case null:return 1;case not(Code.A or null):return 7;}", 7, 0];
        yield return ["named_type", "Code? value=Code.A;switch(value){case Code and var number:return (int)number;case null:return 0;}return 1;", 7, 0];
        yield return ["goto_null", "int? value=7;switch(value){case 7:goto case (null);case null:return 7;}return 0;", 7, 0];
        yield return ["goto_zero", "int? value=null;switch(value){case null:goto case 0;case 0:return 7;}return 0;", 7, 0];
        yield return ["goto_min", "int? value=null;switch(value){case null:goto case int.MinValue;case int.MinValue:return 7;}return 0;", 7, 0];
        yield return ["goto_default", "int? value=7;switch(value){case 7:goto default;default:return 7;}", 7, 0];
        yield return ["goto_entry", "int? value=7;switch(value){case 7:goto case null;case null:case int number when number<0:number=7;return number;default:return 0;}", 7, 0];
        yield return ["goto_back", "int count=0;int? value=null;switch(value){case 7:if(++count<2)goto case null;return count+5;case null:goto case 7;}return 0;", 7, 0];
        yield return ["owning", "Leaf? value=Make();switch(value){case Leaf item:return item.Value;case null:return 0;}return 1;", 7, 1];
        yield return ["owning_type_only", "switch(Make()){case Leaf:return 7;case null:return 0;}return 1;", 7, 1];
        yield return ["owning_whole", "Leaf? value=Make();switch(value){case not null and var whole: return ((Leaf)whole).Value;case null:return 0;}return 1;", 7, 1];
        yield return ["owning_null", "Leaf? value=null;switch(value){case var whole:return whole is null?7:0;}", 7, 0];
        yield return ["owning_retry", "Leaf? value=Make();switch(value){case Leaf and var item when Observe(in item):return 0;case Leaf and var item:return item.Value;case null:return 1;}return 2;", 7, 1];
        yield return ["owner_unmatched", "switch(Make()){case null:return 0;}Leaf next=new(){Value=7};return next.Value;", 7, 2];
        yield return ["owner_empty", "switch(Make()){}Leaf next=new(){Value=7};return next.Value;", 7, 2];
        yield return ["owner_goto", "switch(Make()){case Leaf item:goto case null;case null:{Leaf next=new(){Value=7};return next.Value;}}return 0;", 7, 2];
        yield return ["owner_default", "switch(Make()){case null:return 0;default:return 7;}", 7, 1];
        yield return ["guard_output", "int? value=7;switch(value){case >0 when Output(out var leaf):return 0;default:{Leaf next=new(){Value=7};return next.Value;}}", 7, 2];
        yield return ["grouped_output", "int? value=7;switch(value){case >0 when Output(out var first):case >0 when Output(out var second):return 0;default:return 7;}", 7, 2];
        yield return ["continue", "int result=0;for(int i=0;i<3;i++){switch(Make()){case Leaf item:result+=item.Value;continue;default:return 0;}}return result;", 21, 3];
        yield return ["nested", "int? value=null;switch(value){case null:switch(Make()){case Leaf item:return item.Value;default:return 0;}default:return 1;}", 7, 1];
        yield return ["ref_restore", "Leaf? value=Make();int result=Take(ref value);return value is null?result:0;", 7, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Nullable_labels_control_flow_and_resources_match_csharp(string name, string body, int expected, int allocations)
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
    [InlineData("int? value=7;switch(value){case null:break;case null:break;}return 0;", "SHP3025")]
    [InlineData("int? value=7;switch(value){case 7:break;case (7):break;}return 0;", "SHP3025")]
    [InlineData("int? value=7;switch(value){case >0:break;case 7:break;}return 0;", "SHP3022")]
    [InlineData("int? value=7;switch(value){case null:goto case 7;}return 0;", "SHP3025")]
    [InlineData("int? value=7;switch(value){case null when true:goto case null;}return 0;", "SHP3025")]
    [InlineData("int? value=7;switch(value){case true:break;}return 0;", "SHP3020")]
    [InlineData("byte? value=7;switch(value){case 256:break;}return 0;", "SHP3020")]
    [InlineData("int? value=7;switch(value){case byte number:return number;}return 0;", "SHP3029")]
    [InlineData("int? value=7;switch(value){case int number:break;}return number;", "SHP1002")]
    [InlineData("switch(Pick()){case int first when first>0:case int second:return first;default:return 0;}", "SHP2001")]
    [InlineData("int result;switch(Pick()){case null:result=0;break;case >0:result=7;break;}return result;", "SHP2001")]
    [InlineData("int result;switch(Pick()){case var whole when Number(out result):break;}return result;", "SHP2001")]
    [InlineData("int result;switch(Pick()){case >0 when Number(out result):return 0;case var whole:return result;}", "SHP2001")]
    [InlineData("switch(Pick()){case 7:goto case null;case null:case int number when number<0:return number;default:return 0;}", "SHP2001")]
    [InlineData("int? value=7;switch(value){case >0:value=8;}return 0;", "SHP3026")]
    public void Invalid_labels_coverage_and_flow_are_rejected(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("Leaf? value=Make();switch(value){case Leaf item when Consume(item):return 0;default:return 7;}", "OWN2006")]
    [InlineData("Leaf? value=Make();switch(value){case Leaf item when (item.Value=8)>0:return 0;default:return 7;}", "SHP3006")]
    [InlineData("Leaf? value=Make();switch(value){case Leaf first and var second:break;}return 7;", "SHP3023")]
    [InlineData("Leaf? value=Make();switch(value){}return value is null?0:7;", "OWN2001")]
    [InlineData("Leaf? value=Make();switch(value){case {} item:break;}switch(value){}return 7;", "OWN2001")]
    [InlineData("Leaf? value=Make();switch(value){case {Value:7}:break;}return 7;", "SHP3029")]
    public void Owned_permissions_and_remaining_pattern_boundaries_are_checked(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("static int Bad(in Leaf? value){switch(value){}return 0;}", "OWN2006")]
    [InlineData("static int Bad(ref Leaf? value){switch(value){}return 0;}", "OWN2001")]
    [InlineData("static ref int Bad(Leaf? value,ref int fallback){switch(value){case Leaf item:return ref item.Value;default:return ref fallback;}}", "SHP3010")]
    [InlineData("static ref readonly int View(in Leaf value)=>ref value.Value;static int Bad(int? value){switch(value){case >0 when View(new Leaf())==0:return 7;default:return 0;}}", "SHP3010")]
    public void Borrowed_inputs_and_return_sources_remain_checked(string helper, string code) =>
        Reject("class Leaf{public int Value;}static class Program{"+helper+"static int Main()=>0;}", code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Abandoned_owners_are_released_before_following_allocations()
    {
        foreach (var name in new[] { "owner_unmatched", "owner_empty", "owner_goto", "guard_output" })
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
        }
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "range" or "bool_niche" or "owning_whole" or "owning_retry" or "owner_goto")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_nullable_dispatch_preserves_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
