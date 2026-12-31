using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticReadonlySpanTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        enum Sign{Minus=-7,Plus=7}
        enum Token:byte{Seven=7}
        struct Empty{}
        struct Packet{public byte Tag;public int Value;public char End;}
        readonly record struct Point(int X,int Y);
        readonly record struct Pair(Point First,Point Second);
        static class Program{
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["integers", "ReadOnlySpan<int> s=[1,3,4,9];return s[1]+s[2];"];
        yield return ["arithmetic", "const int N=3;ReadOnlySpan<int> s=[N+4,~0,-7,default];return s[0]+s[1]+s[2]+s[3]+8;"];
        yield return ["bytes", "ReadOnlySpan<byte> s=[unchecked((byte)263),default];return s[0]+s[1];"];
        yield return ["chars", "ReadOnlySpan<char> s=['中','7',unchecked((char)65543)];return s[0]=='中'&&s[1]=='7'?s[2]:0;"];
        yield return ["bools", "ReadOnlySpan<bool> s=[true,!true,default];return s[0]&&!s[1]&&!s[2]?7:0;"];
        yield return ["enums", "ReadOnlySpan<Sign> s=[Sign.Minus,Sign.Plus,default];return (int)s[1]+(int)s[2];"];
        yield return ["byte_enum", "ReadOnlySpan<Token> s=[Token.Seven,unchecked((Token)255)];return (int)s[0]+(int)s[1]-255;"];
        yield return ["padded", "ReadOnlySpan<Packet> s=[new(){Tag=3,Value=4,End='中'},default];return s[0].End=='中'?s[0].Tag+s[0].Value+s[1].Value:0;"];
        yield return ["records", "ReadOnlySpan<Point> s=[new(3,4),default];return s[0].X+s[0].Y+s[1].X;"];
        yield return ["default_overwrite", "ReadOnlySpan<Point> s=[new(99,7){X=default}];return s[0].X+s[0].Y;"];
        yield return ["aggregate_overwrite", "ReadOnlySpan<Pair> s=[new(new(99,8),new(3,4)){First=new Point(){Y=0}}];return s[0].First.X+s[0].Second.X+s[0].Second.Y;"];
        yield return ["identity", "ReadOnlySpan<Sign> s=[(Sign)7];return (int)s[0];"];
        yield return ["zero_size", "ReadOnlySpan<Empty> s=[new(),default,new()];return s[1..].Length+5;"];
        yield return ["returned", "return Data()[1]+Data()[2];", "static ReadOnlySpan<int> Data()=>[1,3,4,9];"];
        yield return ["returned_range", "return Data()[0]+Data()[1];", "static ReadOnlySpan<int> Data(){ReadOnlySpan<int> s=[1,3,4,9];return s[1..^1];}"];
        yield return ["forwarded", "return Echo(Data())[0];", "static ReadOnlySpan<int> Data()=>[7];static ReadOnlySpan<int> Echo(ReadOnlySpan<int> s)=>s;"];
        yield return ["conditional", "ReadOnlySpan<int> s=[3,4];return Choose(true,s)[0]+Choose(false,s)[1];", "static ReadOnlySpan<int> Choose(bool b,ReadOnlySpan<int> s)=>b?[3]:s;"];
        yield return ["loop", "int n=0;for(int i=0;i<7;i++){ReadOnlySpan<int> s=[1,2];n+=s[0];}return n;"];
        yield return ["generic", "return Count<int>()+6;", "static int Count<T>() where T:unmanaged{ReadOnlySpan<T> s=[default];return s.Length;}"];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Constants_match_csharp_without_stack_buffers_or_owned_allocations(string name, string body, string helpers = "")
    {
        _ = name;
        var source = Source(body, helpers);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        var instructions = compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        Assert.Contains(instructions, i => i is LirStaticView);
        Assert.DoesNotContain(instructions, i => i is LirStackAlloc);
        Assert.DoesNotContain(compilation.Lir.Functions.SelectMany(f => f.Slots), s => s.IsStackBuffer);
        var ir = compilation.EmitLlvm();
        Assert.Contains("private unnamed_addr constant", ir);
        Assert.DoesNotContain("@sharpest_alloc", ir);
    }

    [Fact]
    public void Ref_struct_can_return_a_field_with_static_readonly_storage()
    {
        var source = Source("Row r=Make();return r.Items()[0];", "static Row Make()=>new(ReadOnlySpan<int>.Empty);")
            .Replace("static class Program", "readonly ref struct Row{readonly ReadOnlySpan<int> data;public Row(ReadOnlySpan<int> ignored){data=[7];}public ReadOnlySpan<int> Items()=>data;}static class Program");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var make = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name == "Make");
        Assert.True(Assert.Single(make.Symbol.BorrowReturnSources).IsStatic);
    }

    [Fact]
    public void Aggregate_static_views_can_be_returned_and_keep_static_provenance()
    {
        var compilation = FrontendTests.Compile(Source("var s=Data();return s[0].X+s[0].Y;",
            "static ReadOnlySpan<Point> Data()=>[new(3,4)];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var data = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name == "Data");
        Assert.True(Assert.Single(data.Symbol.BorrowReturnSources).IsStatic);
        var ir = compilation.EmitLlvm().Replace("\r\n", "\n");
        foreach (var function in compilation.Lir!.Functions)
        {
            var text = ir.Split("; " + function.Symbol.FullName + "\n", StringSplitOptions.None)[1].Split("\n}", StringSplitOptions.None)[0];
            foreach (var slot in function.Slots.Where(s => s.IsStaticBorrowRoot))
                Assert.DoesNotContain($"%v{slot.Id} = alloca", text);
        }
    }

    [Fact]
    public void Static_bytes_are_deduplicated_only_with_compatible_alignment()
    {
        var compilation = FrontendTests.Compile(Source("return A()[0]+B()[0]+C()[0]+D()[0]+E()[0]-11;", """
            static ReadOnlySpan<int> A()=>[7];
            static ReadOnlySpan<int> B()=>[7];
            static ReadOnlySpan<byte> C()=>[7,0,0,0];
            static ReadOnlySpan<int> D()=>[8];
            static ReadOnlySpan<byte> E()=>[0];
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(18, compilation.Interpret());
        var globals = Regex.Matches(compilation.EmitLlvm(), @"(?m)^@sharpest_view\d+ = .*$").Select(m => m.Value).ToArray();
        Assert.Equal(4, globals.Length);
        Assert.Contains(globals, line => line.Contains("[4 x i8]") && line.TrimEnd().EndsWith("align 4"));
        Assert.Contains(globals, line => line.Contains("[4 x i8]") && line.TrimEnd().EndsWith("align 1"));
    }

    [Theory]
    [InlineData("int n=3;ReadOnlySpan<int> s=[n,4];return s[0]+s[1];")]
    [InlineData("int n=0;ReadOnlySpan<int> s=[Mark(ref n),4];return n==1?s[0]+s[1]:0;")]
    [InlineData("Span<int> s=[3,4];s[0]=4;return s[0]+s[1]-1;")]
    [InlineData("ReadOnlySpan<int> source=[3,4];ReadOnlySpan<int> s=[..source];return s[0]+s[1];")]
    [InlineData("ReadOnlySpan<Dynamic> s=[new(3)];return s[0].Value;")]
    public void Dynamic_values_constructors_spreads_and_writable_spans_keep_normal_evaluation(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, "static int Mark(ref int n){n++;return 3;}").Replace("static class Program", "struct Dynamic{public int Value;public Dynamic(int n){Value=n+4;}}static class Program"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Contains(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions), i => i is LirStackAlloc);
    }

    [Theory]
    [InlineData("static ReadOnlySpan<int> Bad(int n)=>[n];", "return 0;", "SHP3010")]
    [InlineData("static Span<int> Bad()=>[7];", "return 0;", "SHP3010")]
    [InlineData("", "ReadOnlySpan<int> s=[7];s[0]=1;return 0;", "SHP3006")]
    [InlineData("", "ReadOnlySpan<int> s=[7];Span<int> writable=s;return 0;", "SHP1004")]
    [InlineData("static ReadOnlySpan<int> Choose(bool b,ReadOnlySpan<int> s)=>b?[7]:s;", "int[] a={3};var s=Choose(true,a);a[0]=4;return s[0];", "OWN2002")]
    public void Return_and_mutation_checks_remain_enforced(string helpers, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "chars" or "padded" or "default_overwrite" or "aggregate_overwrite" or "returned_range" or "zero_size")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], row.Length > 2 ? (string)row[2] : ""), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_static_layout_and_returned_views_preserve_values(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
