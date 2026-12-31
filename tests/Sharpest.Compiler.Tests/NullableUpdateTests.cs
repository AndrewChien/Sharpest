using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableUpdateTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        enum Bits:byte{None=0,One=1,Three=3,Seven=7}
        enum Code{None=0,One=1,Seven=7}
        class Leaf{public int Value;}
        class Cell{public int? Value;public int? Item{get;set;}public ref int? Slot(ref int calls){calls++;return ref Value;}}
        static class Program{
            static int Index(ref int calls){calls++;return 0;}
            static int? Replace(ref int? x){x=99;return 4;}
            static int? Next(ref int calls){calls++;return 4;}
            static bool Output(out int n){n=7;return true;}
            static int? Owned(Leaf value)=>value.Value;
            static int? Grow(ref List<int?> values){values.Add(7);return 4;}
            static int? ReplaceCell(ref Cell cell){cell=new Cell();return 4;}
            static int? Add(ref int? x,int? y)=>x+=y;
        """ + extra + "static int Main(){" + body + "}}";

    private static string Number(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null";
    private static string Boolean(bool? value) => value is null ? "null" : value.Value ? "true" : "false";

    public static IEnumerable<object[]> Integers()
    {
        foreach (var op in new[] { "+", "-", "*", "/", "%", "<<", ">>", "&", "|", "^" })
        foreach (var first in new int?[] { null, -13 })
        foreach (var second in new int?[] { null, 2 })
        {
            var value = first;
            switch (op)
            {
                case "+": value += second; break;
                case "-": value -= second; break;
                case "*": value *= second; break;
                case "/": value /= second; break;
                case "%": value %= second; break;
                case "<<": value <<= second; break;
                case ">>": value >>= second; break;
                case "&": value &= second; break;
                case "|": value |= second; break;
                case "^": value ^= second; break;
            }
            yield return [$"{op}_{first}_{second}", $"int? x={Number(first)};int? y={Number(second)};int? z=x{op}=y;return (x??99)+(z??99);", (value ?? 99) * 2, 0];
        }
    }

    public static IEnumerable<object[]> Booleans()
    {
        foreach (var op in new[] { "&", "|", "^" })
        foreach (var first in new bool?[] { null, false, true })
        foreach (var second in new bool?[] { null, false, true })
        {
            var expected = op switch { "&" => first & second, "|" => first | second, _ => first ^ second };
            yield return [$"{op}_{first}_{second}", $"bool? x={Boolean(first)};bool? y={Boolean(second)};bool? z=x{op}=y;return (x.HasValue?(x.Value?1:0):2)*3+(z.HasValue?(z.Value?1:0):2);",
                (expected is null ? 2 : expected.Value ? 1 : 0) * 4, 0];
        }
    }

    public static IEnumerable<object[]> Values()
    {
        yield return ["pre_increment", "int? x=6;int? y=++x;return (x??99)+(y??99);", 14, 0];
        yield return ["post_increment", "int? x=6;int? y=x++;return (x??99)+(y??99);", 13, 0];
        yield return ["pre_decrement", "int? x=8;int? y=--x;return (x??99)+(y??99);", 14, 0];
        yield return ["post_decrement", "int? x=8;int? y=x--;return (x??99)+(y??99);", 15, 0];
        yield return ["pre_null", "int? x=null;int? y=++x;return x is null&&y is null?7:0;", 7, 0];
        yield return ["post_null", "int? x=null;int? y=x--;return x is null&&y is null?7:0;", 7, 0];
        yield return ["byte_wrap", "byte? x=255;byte? y=x++;return (x??99)+(y??99);", 255, 0];
        yield return ["byte_underflow", "byte? x=0;--x;return x??99;", 255, 0];
        yield return ["char_wrap", "char? x=(char)65535;char? y=++x;return (int)y.Value;", 0, 0];
        yield return ["char_underflow", "char? x=(char)0;x--;return (int)x.Value;", 65535, 0];
        yield return ["byte_add", "byte? x=250;byte? y=x+=7;return (x??99)+(y??99);", 2, 0];
        yield return ["byte_nullable_add", "byte? x=250;byte? z=7;byte? y=x+=z;return (x??99)+(y??99);", 2, 0];
        yield return ["byte_nullable_null", "byte? x=250;byte? z=null;x+=z;return x is null?7:0;", 7, 0];
        yield return ["byte_bitwise", "byte? x=255;x&=7;x^=3;x|=8;return x??99;", 12, 0];
        yield return ["byte_shift", "byte? x=7;int? y=8;x<<=y;return x??99;", 0, 0];
        yield return ["byte_shift_null", "byte? x=7;int? y=null;x>>=y;return x is null?7:0;", 7, 0];
        yield return ["char_add", "char? x='A';x+=(char)1;return (int)x.Value;", 66, 0];
        yield return ["enum_post", "Bits? x=Bits.Three;Bits? y=x++;return (int)x.Value+(int)y.Value;", 7, 0];
        yield return ["enum_pre_null", "Code? x=null;Code? y=--x;return x is null&&y is null?7:0;", 7, 0];
        yield return ["enum_underflow", "Bits? x=Bits.None;--x;return (int)x.Value;", 255, 0];
        yield return ["enum_bits", "Bits? x=Bits.One;x|=Bits.Seven;x&=Bits.Three;x^=Bits.One;return (int)x.Value;", 2, 0];
        yield return ["enum_add", "Bits? x=Bits.Three;x+=4;return (int)x.Value;", 7, 0];
        yield return ["enum_null_add", "Bits? x=Bits.Three;x+=null;return x is null?7:0;", 7, 0];
        yield return ["enum_null_subtract", "Bits? x=Bits.Three;x-=null;return x is null?7:0;", 7, 0];
        yield return ["enum_nullable_underlying", "Bits? x=Bits.Three;byte? n=4;x+=n;return (int)x.Value;", 7, 0];
        yield return ["enum_subtract", "Bits? x=Bits.Seven;Bits? y=Bits.Three;x-=y;return (int)x.Value;", 4, 0];
        yield return ["enum_zero", "Bits? x=Bits.Seven;x&=0;return (int)x.Value;", 0, 0];
        yield return ["right_replaces_target", "int? x=3;int? y=x+=Replace(ref x);return (x??99)+(y??99);", 14, 0];
        yield return ["right_runs_when_null", "int? x=null;int calls=0;x+=Next(ref calls);return calls+(x is null?6:0);", 7, 0];
        yield return ["null_rhs", "int? x=3;x+=null;return x is null?7:0;", 7, 0];
        yield return ["default_rhs", "int? x=3;x+=default(int?);return x is null?7:0;", 7, 0];
        yield return ["default_byte", "byte? x=3;x+=(default(byte?));return x is null?7:0;", 7, 0];
        yield return ["default_bool", "bool? x=false;x|=default(bool?);return x is null?7:0;", 7, 0];
        yield return ["default_enum", "Bits? x=Bits.Three;x&=default(Bits?);return x is null?7:0;", 7, 0];
        yield return ["skip_division", "int? x=null;x/=0;x%=0;return x is null?7:0;", 7, 0];
        yield return ["array_once", "int?[] x={3};int calls=0;int? y=x[Index(ref calls)]+=4;return calls+(x[0]??99)+(y??99);", 15, 1];
        yield return ["array_post_once", "int?[] x={3};int calls=0;int? y=x[Index(ref calls)]++;return calls+(x[0]??99)+(y??99);", 8, 1];
        yield return ["span_once", "int?[] x={3};Span<int?> view=x;int calls=0;view[Index(ref calls)]+=4;return calls+(view[0]??99);", 8, 1];
        yield return ["ref_element", "int?[] x={6};ref int? value=ref x[0];int? old=value++;return (old??99)+(x[0]??99);", 13, 1];
        yield return ["struct_field", "Pair value=new(){Value=3};value.Value+=4;return value.Value??99;", 7, 0];
        yield return ["list", "List<int?> x=new(1){3};int calls=0;int? y=++x[Index(ref calls)];return calls+(x[0]??99)+(y??99);", 9, 1];
        yield return ["ref_return_once", "Cell x=new(){Value=3};int calls=0;int? y=x.Slot(ref calls)+=4;return calls+(x.Value??99)+(y??99);", 15, 1];
        yield return ["property", "Cell x=new(){Item=6};int? old=x.Item++;int? y=++x.Item;return (old??99)+(y??99)+(x.Item??99);", 22, 1];
        yield return ["field", "Cell x=new(){Value=3};x.Value+=4;return x.Value??99;", 7, 1];
        yield return ["field_reentrant", "Cell x=new(){Value=3};x.Value+=Replace(ref x.Value);return x.Value??99;", 7, 1];
        yield return ["ref_parameter", "int? x=3;int? y=Add(ref x,4);return (x??99)+(y??99);", 14, 0];
        yield return ["eager_out", "bool? x=null;x&=Output(out int n);return n;", 7, 0];
        yield return ["false_eager_out", "bool? x=false;x&=Output(out int n);return n;", 7, 0];
        yield return ["right_owner", "int? x=null;x+=Owned(new Leaf{Value=7});return x is null?7:0;", 7, 1];
        yield return ["loop", "int? x=0;for(int i=0;i<3;i++){x+=2;}x++;return x??99;", 7, 0];
        yield return ["wrap", "int? x=2147483647;int? y=++x;return y??99;", int.MinValue, 0];
        yield return ["nested", "int? x=1;int? y=2;int? z=x+=(y+=4);return (x??99)+(y??99)+(z??99);", 20, 0];
        yield return ["pre_post_snapshot", "int? x=3;int? y=x++ + ++x;return (x??99)+(y??99);", 13, 0];
        yield return ["result_snapshot", "int? x=3;int? y=(x+=4)+(x=9);return (x??99)+(y??99);", 25, 0];
    }

    [Theory]
    [MemberData(nameof(Integers))]
    [MemberData(nameof(Booleans))]
    [MemberData(nameof(Values))]
    public void Updates_match_csharp_and_preserve_resources(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body).Replace("class Leaf", "struct Pair{public int? Value;}class Leaf");
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int? x;x+=1;return 0;", "SHP2001")]
    [InlineData("int? x;x++;return 0;", "SHP2001")]
    [InlineData("bool? x=true;x++;return 0;", "SHP1004")]
    [InlineData("Leaf? x=null;x+=new Leaf();return 0;", "SHP1004")]
    [InlineData("bool? x=null;x+=true;return 0;", "SHP1004")]
    [InlineData("byte? x=1;int? y=2;x+=y;return 0;", "SHP1004")]
    [InlineData("char? x='A';int y=2;x+=y;return 0;", "SHP1004")]
    [InlineData("List<int?> x=new(1){3};x[0]+=Grow(ref x);return 0;", "OWN2002")]
    [InlineData("Cell x=new(){Value=3};x.Value+=ReplaceCell(ref x);return 0;", "OWN2002")]
    [InlineData("int? x=3;ref readonly int? y=ref x;y++;return 0;", "SHP3006")]
    [InlineData("int?[] x={3};ReadOnlySpan<int?> view=x;view[0]+=4;return 0;", "SHP3006")]
    [InlineData("Bits? x=Bits.One;x*=2;return 0;", "SHP1004")]
    public void Invalid_updates_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in int? x){x++;}", "SHP3006")]
    [InlineData("static void Bad(out int? x){x+=1;}", "SHP2001")]
    [InlineData("static void Bad(in Cell x){x.Value+=1;}", "SHP3006")]
    public void Parameter_permissions_remain_enforced(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("class More{public int? Value{get;private set;}}", "More x=new();x.Value++;", "SHP1006")]
    [InlineData("class More{public int? Value{get;init;}}", "More x=new();x.Value+=1;", "SHP3051")]
    [InlineData("class More{public int? Value{get;}}", "More x=new();x.Value++;", "SHP3004")]
    [InlineData("struct More{public int? Value{get;set;}}", "new More().Value++;", "SHP3004")]
    public void Property_permissions_remain_enforced(string declaration, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;").Replace("class Leaf", declaration + "class Leaf"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("byte? x=1;int? y=2;x+=y;return 0;")]
    [InlineData("byte? x=1;x+=256;return 0;")]
    [InlineData("char? x='A';int y=2;x+=y;return 0;")]
    public void Narrowing_rejections_agree_with_csharp(string body)
    {
        var error = Record.Exception(() => CSharpDifferentialTests.ExecuteCSharp(Source(body)));
        Assert.NotNull(error);
        Assert.Contains("CS0266", error.Message);
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1004");
    }

    [Theory]
    [InlineData("int? x=3;x+=default;return 0;")]
    [InlineData("byte? x=3;x+=(default);return 0;")]
    [InlineData("bool? x=false;x|=default;return 0;")]
    [InlineData("Bits? x=Bits.Three;x&=default;return 0;")]
    public void Untyped_defaults_are_rejected_like_csharp(string body)
    {
        var error = Record.Exception(() => CSharpDifferentialTests.ExecuteCSharp(Source(body)));
        Assert.NotNull(error);
        Assert.Contains("CS8310", error.Message);
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1004");
    }

    [Fact]
    public void Non_null_division_keeps_the_existing_panic()
    {
        var compilation = FrontendTests.Compile(Source("int? x=7;x/=0;return x??99;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    public static IEnumerable<object[]> Native()
    {
        var booleanCases = Booleans().ToArray();
        var helpers = string.Concat(booleanCases.Select((c, i) => $"static int B{i}(){{{c[1]}}}"));
        var checks = string.Concat(booleanCases.Select((c, i) => $"if(B{i}()!={c[2]})return {i + 1};")) + "return 0;";
        foreach (var optimize in new[] { false, true })
        {
            yield return ["booleans", Source(checks, helpers), 0, optimize];
            yield return ["narrow", Source("byte? x=255;byte? old=x++;char? c=(char)0;--c;Bits? b=Bits.None;--b;if(x!=0||old!=255||c!=(char)65535||b!=(Bits)255)return 0;b+=null;return b is null?7:0;"), 7, optimize];
            yield return ["effects", Source("int?[] x={3};int calls=0;int? a=x[Index(ref calls)]++;int? b=x[Index(ref calls)]+=4;return calls+(a??99)+(b??99)+(x[0]??99);"), 21, optimize];
            yield return ["nullable", Source("int? x=null;x/=0;x+=Owned(new Leaf());bool? b=null;b&=Output(out int n);return x is null?n:0;"), 7, optimize];
            yield return ["property", Source("Cell x=new(){Value=3};int calls=0;int? y=x.Slot(ref calls)+=4;x.Item=y;int? old=x.Item++;return calls+(old??99)+(x.Item??99);"), 16, optimize];
            yield return ["division_panic", Source("int? x=7;x/=0;return x??99;"), 70, optimize];
        }
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_updates_match_reference(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
