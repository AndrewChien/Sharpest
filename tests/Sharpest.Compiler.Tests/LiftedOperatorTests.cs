using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LiftedOperatorTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        enum Bits:byte{None=0,One=1,Three=3,Seven=7}
        enum Code{None=0,One=1,Seven=7}
        class Leaf{public int Value;}
        readonly record struct Pair(int Value);
        static class Program{
            static int? Next(ref int calls,int digit,int? value){calls=calls*10+digit;return value;}
            static int? Replace(ref int? value){value=9;return 4;}
            static bool Output(out int value){value=7;return true;}
            static int? Owned(Leaf value)=>value.Value;
        """ + extra + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Integers()
    {
        foreach (var op in new[] { "+", "-", "*", "/", "%", "<<", ">>", "&", "|", "^" })
        foreach (var left in new int?[] { null, -13 })
        foreach (var right in new int?[] { null, 2 })
        {
            int? expected = op switch
            {
                "+" => left + right, "-" => left - right, "*" => left * right,
                "/" => left / right, "%" => left % right, "<<" => left << right,
                ">>" => left >> right, "&" => left & right, "|" => left | right,
                _ => left ^ right
            };
            yield return [$"{op}_{left}_{right}", $"int? x={Number(left)};int? y={Number(right)};return (x{op}y)??99;", expected ?? 99];
        }
        foreach (var op in new[] { "==", "!=", "<", "<=", ">", ">=" })
        foreach (var left in new int?[] { null, 2, 7 })
        foreach (var right in new int?[] { null, 2, 7 })
        {
            var expected = op switch
            {
                "==" => left == right, "!=" => left != right, "<" => left < right,
                "<=" => left <= right, ">" => left > right, _ => left >= right
            };
            yield return [$"{op}_{left}_{right}", $"int? x={Number(left)};int? y={Number(right)};return x{op}y?7:0;", expected ? 7 : 0];
        }
    }

    private static string Number(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null";
    private static string Boolean(bool? value) => value is null ? "null" : value.Value ? "true" : "false";

    public static IEnumerable<object[]> Booleans()
    {
        foreach (var op in new[] { "&", "|", "^", "==", "!=" })
        foreach (var left in new bool?[] { null, false, true })
        foreach (var right in new bool?[] { null, false, true })
        {
            bool? expected = op switch
            {
                "&" => left & right, "|" => left | right, "^" => left ^ right,
                "==" => left == right, _ => left != right
            };
            var result = op is "==" or "!=" ? "return value?1:0;" : "return value.HasValue?(value.Value?1:0):2;";
            yield return [$"{op}_{left}_{right}", $"bool? x={Boolean(left)};bool? y={Boolean(right)};var value=x{op}y;" + result,
                expected is null ? 2 : expected.Value ? 1 : 0];
        }
    }

    public static IEnumerable<object[]> Values()
    {
        yield return ["negate", "int? x=7;return (-x)??99;", -7];
        yield return ["identity", "byte? x=7;int? y=+x;return y??99;", 7];
        yield return ["complement", "char? x='A';return (~x)??99;", -66];
        yield return ["not", "bool? x=true;return (!x)??true?1:0;", 0];
        yield return ["negate_null", "int? x=null;return (-x)??99;", 99];
        yield return ["identity_null", "byte? x=null;return (+x)??99;", 99];
        yield return ["complement_null", "char? x=null;return (~x)??99;", 99];
        yield return ["not_null", "bool? x=null;return (!x).HasValue?0:7;", 7];
        yield return ["mixed_left", "int? x=3;return (x+4)??99;", 7];
        yield return ["mixed_right", "int? x=4;return (3+x)??99;", 7];
        yield return ["explicit_assignment", "int? x=3;x=x+4;return x??99;", 7];
        yield return ["mixed_bool", "bool? x=null;return (false&x)??true?0:7;", 7];
        yield return ["mixed_comparison", "byte? x=7;return x==7&&7>=x?7:0;", 7];
        yield return ["mixed_width", "byte? x=3;char? y=(char)4;int? z=x+y;return z??99;", 7];
        yield return ["untyped_right_null", "int? x=7;return (x+null)??99;", 99];
        yield return ["untyped_left_null", "int x=7;return (null+x)??99;", 99];
        yield return ["untyped_relation", "int? x=7;return null<x?0:7;", 7];
        yield return ["untyped_bool", "bool? x=false;return (x&null)??true?0:7;", 7];
        yield return ["null_pair", "return null==null?7:0;", 7];
        yield return ["enum_complement", "Bits? x=Bits.One;Bits? y=~x;return (int)y.Value;", 254];
        yield return ["enum_and", "Bits? x=Bits.Three;Bits? y=Bits.Seven;Bits? z=x&y;return (int)z.Value;", 3];
        yield return ["enum_byte_add", "Bits? x=Bits.Three;Bits? y=x+4;return (int)y.Value;", 7];
        yield return ["enum_byte_subtract", "Bits? x=Bits.Seven;Bits? y=Bits.Three;byte? z=x-y;return z??99;", 4];
        yield return ["enum_left_add", "Code? x=Code.One;Code? y=6+x;return (int)y.Value;", 7];
        yield return ["enum_zero_equal", "Bits? x=Bits.None;return x==0?7:0;", 7];
        yield return ["enum_zero_or", "Bits? x=Bits.Seven;Bits? y=0|x;return (int)y.Value;", 7];
        yield return ["enum_null", "Code? x=null;Code? y=x+1;return y is null?7:0;", 7];
        yield return ["enum_relation", "Bits? x=Bits.Three;Bits? y=Bits.Seven;return x<y?7:0;", 7];
        yield return ["enum_relation_null", "Bits? x=null;Bits? y=Bits.Seven;return x<y?0:7;", 7];
        yield return ["enum_byte_wrap", "Bits? x=Bits.None;Bits? y=x-1;return (int)y.Value;", 255];
        yield return ["snapshot", "int? x=3;int? y=x+Replace(ref x);return (y??0)+(x??0);", 16];
        yield return ["both_evaluated", "int calls=0;int? y=Next(ref calls,1,null)+Next(ref calls,2,7);return calls+(y is null?1:0);", 13];
        yield return ["comparison_evaluated", "int calls=0;bool y=Next(ref calls,1,null)<Next(ref calls,2,7);return calls+(y?0:1);", 13];
        yield return ["skip_division", "int? x=null;int? y=0;return (x/y)??7;", 7];
        yield return ["skip_remainder", "int? x=null;int? y=0;return (x%y)??7;", 7];
        yield return ["shift_mask", "int? x=7;int? y=32;return (x<<y)??99;", 7];
        yield return ["shift_negative", "int? x=1;int? y=-1;return (x<<y)??99;", int.MinValue];
        yield return ["wrap", "int? x=2147483647;return (x+1)??99;", int.MinValue];
        yield return ["out_is_eager", "bool? x=null;bool? y=x&Output(out int n);return n;", 7];
        yield return ["short_circuit_after_lift", "int? x=null;int n;bool y=(x<7)&&Output(out n);return y?0:7;", 7];
        yield return ["borrowed", "int? x=3;return Add(in x,4)??99;", 7];
        yield return ["conditional_return", "bool? x=null;return RefRead(in x)?0:7;", 7];
        yield return ["chain", "int[]? x=new int[]{3,4};return ((x?.Length+5)*2)??99;", 14];
        yield return ["loop", "int? x=null;for(int i=0;i<3;i++){x=(x??0)+2;}return (x+1)??99;", 7];
    }

    [Theory]
    [MemberData(nameof(Integers))]
    [MemberData(nameof(Booleans))]
    [MemberData(nameof(Values))]
    public void Values_match_csharp(string name, string body, int expected)
    {
        _ = name;
        var source = Source(body, "static int? Add(in int? x,int? y)=>x+y;static bool RefRead(in bool? x)=>(!x)==true;");
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(name == "chain" ? 1 : 0, result.AllocationCount);
    }

    [Fact]
    public void Right_operand_owners_are_evaluated_and_cleaned_even_when_left_is_null()
    {
        var compilation = FrontendTests.Compile(Source("int? x=null;int? y=x+Owned(new Leaf{Value=7});return y is null?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    [Fact]
    public void Scalar_snapshot_ends_the_left_owner_observation_before_right_owner_transfer()
    {
        var source = Source("Leaf? x=new Leaf{Value=3};int? y=x?.Value+Owned((Leaf)x);return y??99;");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(6, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    [Theory]
    [InlineData("int? x;return (x+1)??0;", "SHP2001")]
    [InlineData("bool? x=null;bool? y=true;return x&&y?1:0;", "SHP1004")]
    [InlineData("bool? x=null;bool? y=true;return x||y?1:0;", "SHP1004")]
    [InlineData("bool? x=true;return (x+true)??false?1:0;", "SHP1004")]
    [InlineData("int? x=1;return (!x)??false?1:0;", "SHP1004")]
    [InlineData("int? x=1;bool? y=true;return x==y?1:0;", "SHP1004")]
    [InlineData("Leaf? x=null;Leaf? y=null;return x==y?1:0;", "SHP1004")]
    [InlineData("Pair? x=new Pair(7);Pair? y=x;return x==y?1:0;", "SHP1004")]
    [InlineData("Bits? x=Bits.One;Code? y=Code.One;return x==y?1:0;", "SHP1004")]
    [InlineData("Bits? x=Bits.One;return (x*2) is null?0:1;", "SHP1004")]
    [InlineData("bool? x=true;x+=true;return 0;", "SHP1004")]
    [InlineData("bool? x=true;return (x++)??false?1:0;", "SHP1004")]
    [InlineData("int? x=null;int n;bool y=(x<7)&&Output(out n);return n;", "SHP2001")]
    [InlineData("int? x=null;Leaf y=new Leaf();int? z=x+Owned(y);return y.Value;", "OWN2001")]
    public void Unsupported_or_uninitialized_operations_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native()
    {
        var truthTable = string.Concat(Booleans().Select((c, index) =>
            $"if(Check{index}()!={(int)c[2]})return {index + 1};")) + "return 0;";
        var helpers = string.Concat(Booleans().Select((c, index) => $"static int Check{index}(){{{c[1]}}}"));
        var arithmetic = "int? x=null;int? y=0;if((x/y) is not null)return 1;" +
            "x=7;y=32;if((x<<y)!=7)return 2;return ((x+3)*2-13)??99;";
        foreach (var optimize in new[] { false, true })
        {
            yield return ["truth_table", Source(truthTable, helpers), 0, optimize];
            yield return ["arithmetic", Source(arithmetic), 7, optimize];
            yield return ["enum", Source("Bits? x=Bits.Three;Bits? y=x+4;byte? z=y-x;return (z??99)+(int)((~x)&Bits.Three).Value;"), 4, optimize];
            yield return ["effects", Source("int calls=0;int? x=Next(ref calls,1,null)+Next(ref calls,2,Owned(new Leaf()));bool? b=null;bool? c=b&Output(out int n);return calls+n+(x is null?1:0);"), 20, optimize];
        }
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
