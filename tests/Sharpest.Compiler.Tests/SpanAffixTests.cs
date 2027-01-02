using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanAffixTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key,Tag;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 0, string types = "", string methods = "") =>
        [name, Source(body, types, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("prefix_and_suffix", "int[] data=[1,3,7],head=[1,3],tail=[3,7];return data.AsSpan().StartsWith(head)&&data.AsSpan().EndsWith(value:tail)?7:0;", 3);
        yield return Case("mismatched_elements", "Span<int> data=stackalloc int[]{1,3,7};return !data.StartsWith([1,7])&&!data.EndsWith([1,7])&&!data.StartsWith([9])&&!data.EndsWith([9])?7:0;");
        yield return Case("empty", "ReadOnlySpan<int> empty=ReadOnlySpan<int>.Empty;ReadOnlySpan<int> data=[1,7];return empty.StartsWith(empty)&&empty.EndsWith(empty)&&data.StartsWith(empty)&&data.EndsWith(empty)&&!empty.StartsWith(data)&&!empty.EndsWith(data)?7:0;");
        yield return Case("longer", "Span<int> data=stackalloc int[]{1};ReadOnlySpan<int> value=[1,7];return !data.StartsWith(value)&&!data.EndsWith(value)?7:0;");
        yield return Case("equal_lengths", "ReadOnlySpan<int> data=[1,7];return data.StartsWith(data)&&data.EndsWith(data)&&!data.StartsWith([7,1])&&!data.EndsWith([7,1])?7:0;");
        yield return Case("overlapping_slices", "ReadOnlySpan<int> data=stackalloc int[]{9,1,3,7,9};ReadOnlySpan<int> read=data[1..4];return read.StartsWith(data[1..3])&&read.EndsWith(data[2..4])&&data.StartsWith(data[..2])&&data.EndsWith(data[3..])?7:0;");
        yield return Case("byte", "ReadOnlySpan<byte> data=[0,128,255];return data.StartsWith([(byte)0,(byte)128])&&data.EndsWith([(byte)128,(byte)255])?7:0;");
        yield return Case("utf16", "Span<char> data=stackalloc char[]{'甲','\uD83D','\uDE00'};return data.StartsWith(['甲'])&&data.EndsWith(['\uD83D','\uDE00'])?7:0;");
        yield return Case("wide_integer", "Span<ulong> data=stackalloc ulong[]{ulong.MaxValue,0x8000000000000007UL};return data.StartsWith([ulong.MaxValue])&&data.EndsWith([0x8000000000000007UL])&&!data.EndsWith([7UL])?7:0;");
        yield return Case("bool", "ReadOnlySpan<bool> data=[true,false,true];return data.StartsWith([true,false])&&data.EndsWith([false,true])?7:0;");
        yield return Case("float_default_equality", "ReadOnlySpan<float> data=[float.NaN,-0f,float.PositiveInfinity];return data.StartsWith([-float.NaN,0f])&&data.EndsWith([0f,float.PositiveInfinity])&&!data.StartsWith([1f])?7:0;");
        yield return Case("double_default_equality", "Span<double> data=stackalloc double[]{-double.NaN,-0.0,double.Epsilon};return data.StartsWith([double.NaN,0.0])&&data.EndsWith([0.0,double.Epsilon])&&!data.EndsWith([double.NaN])?7:0;");
        yield return Case("equatable", "Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=7,Tag=70}};return data.StartsWith([new Row{Key=1,Tag=99}])&&data.EndsWith([new Row{Key=7,Tag=999}])?7:0;", types: Row);
        yield return Case("generic", "Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7}};ReadOnlySpan<Row> head=[new(){Key=1}],tail=[new(){Key=7}];return Match<Row>(data,head,tail)?7:0;", types: Row,
            methods: "static bool Match<T>(ReadOnlySpan<T> data,ReadOnlySpan<T> head,ReadOnlySpan<T> tail)where T:unmanaged,IEquatable<T> =>data.StartsWith(head)&&data.EndsWith(tail);");
        yield return Case("readonly_parameter", "Span<int> data=stackalloc int[]{1,7};return Match(data)?7:0;", methods: "static bool Match(ReadOnlySpan<int> data)=>data.StartsWith([1])&&data.EndsWith([7]);");
        yield return Case("source_writable_after_call", "int[] data=[1,7];bool found=data.AsSpan().StartsWith([1]);data=[9];return found&&data[0]==9?7:0;", 2);
        yield return Case("temporary", "return Make().AsSpan().EndsWith([7])?7:0;", 1, methods: "static int[] Make()=>[1,7];");
        yield return Case("once_and_textual_order", "int trace=0;bool found=Data(ref trace).AsSpan().StartsWith(Value(ref trace));return found&&trace==12?7:0;", 2,
            methods: "static int[] Data(ref int trace){trace=trace*10+1;return [1,7];}static int[] Value(ref int trace){trace=trace*10+2;return [1];}");
        yield return Case("longer_value_is_evaluated", "int calls=0;bool found=ReadOnlySpan<int>.Empty.EndsWith(Value(ref calls));return !found&&calls==1?7:0;", 1,
            methods: "static int[] Value(ref int calls){calls++;return [7];}");
        yield return Case("empty_value_is_evaluated", "int calls=0;bool found=ReadOnlySpan<int>.Empty.StartsWith(Value(ref calls));return found&&calls==1?7:0;",
            methods: "static int[] Value(ref int calls){calls++;return [];}");
        yield return Case("view_snapshot", "ReadOnlySpan<int> data=stackalloc int[]{1,7};int index=0;bool found=data.Slice(index,1).StartsWith(data.Slice(index=1,1));return !found&&index==1?7:0;");
        yield return Case("zero_size", "Span<Unit> data=stackalloc Unit[3];ReadOnlySpan<Unit> value=stackalloc Unit[2];return data.StartsWith(value)&&data.EndsWith(value)&&!value.StartsWith(data)&&!value.EndsWith(data)?7:0;",
            types: "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}");
        yield return Case("unrelated_extension", "return 7.StartsWith()&&7.EndsWith()?7:0;",
            types: "static class More{public static bool StartsWith(this int value)=>value==7;public static bool EndsWith(this int value)=>value==7;}");
        yield return Case("user_members", "Other value=default;return value.StartsWith(3)&&value.EndsWith(4)?7:0;",
            types: "struct Other{public bool StartsWith(int value)=>value==3;public bool EndsWith(int value)=>value==4;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Affixes_match_fixed_csharp_without_intermediate_storage(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static readonly string ShortCircuitSource = Source("""
        Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=9},new(){Key=1},new(){Key=9}};
        ReadOnlySpan<Row> value=[new(){Key=2},new(){Key=9}];
        if(data.StartsWith(value)||data.EndsWith(value))return 1;
        if(value.StartsWith(data)||value.EndsWith(data))return 2;
        return data.StartsWith(ReadOnlySpan<Row>.Empty)&&data.EndsWith(ReadOnlySpan<Row>.Empty)?7:0;
        """, "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9||other.Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}");

    [Fact]
    public void Length_guards_and_first_mismatch_skip_later_equality_effects()
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(ShortCircuitSource));
        var compilation = FrontendTests.Compile(ShortCircuitSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Mutable_equality_uses_snapshots_and_preserves_its_allocations()
    {
        var source = Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7}};ReadOnlySpan<Row> value=[new(){Key=1},new(){Key=7}];if(!data.StartsWith(value)||!data.EndsWith(value))return 1;return data[0].Key==1&&data[1].Key==7&&data[0].Calls==0&&data[1].Calls==0?7:0;",
            "struct Row:IEquatable<Row>{public int Key,Calls;public bool Equals(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] effect=new int[1];effect[0]=Key==other.Key?1:0;Key=999;other.Key=888;return effect[0]!=0;}}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(4, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Repeated_queries_share_helpers_across_mutable_and_readonly_views()
    {
        var source = Source("Span<int> data=stackalloc int[]{1,7};ReadOnlySpan<int> read=data;return data.StartsWith([1])&&read.StartsWith([1])&&data.EndsWith([7])&&read.EndsWith([7])?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Equal(2, compilation.Hir!.Functions.Count(function => function.Symbol.Container == "<SpanAffix>"));
    }

    [Theory]
    [InlineData("Span<int> data=stackalloc int[1];data.StartsWith();", "", "SHP3037")]
    [InlineData("Span<int> data=stackalloc int[1];data.EndsWith(data,data);", "", "SHP3037")]
    [InlineData("Span<int> data=stackalloc int[1];data.StartsWith(other:data);", "", "SHP3037")]
    [InlineData("Span<int> data=stackalloc int[1];data.EndsWith(ref data);", "", "SHP3037")]
    [InlineData("Span<int> data=stackalloc int[1];data.StartsWith<int>(data);", "", "SHP3037")]
    [InlineData("Span<int> data=stackalloc int[1];byte[] value=[1];data.StartsWith(value);", "", "SHP1004")]
    [InlineData("Span<int> data=stackalloc int[1];data.EndsWith(1);", "", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data;data.StartsWith([1]);", "", "SHP3013")]
    [InlineData("int[] data;data.AsSpan().StartsWith([1]);", "", "SHP2001")]
    [InlineData("int[] data=[1];int[] moved=data;data.AsSpan().EndsWith([1]);", "", "OWN2001")]
    [InlineData("int[] data=[1];ref int item=ref data[0];data.AsSpan().StartsWith([1]);return item;", "", "OWN2002")]
    [InlineData("int[] data=[1];data.AsSpan().StartsWith(Replace(ref data));", "static int[] Replace(ref int[] data){data=[9];return [1];}", "OWN2002")]
    [InlineData("Span<int> data=stackalloc int[]{1,7};data.Slice(0,1).EndsWith(data.Slice(1,1));", "", "OWN2002")]
    [InlineData("", "static bool Bad<T>(ReadOnlySpan<T> data)=>data.EndsWith(data);", "SHP3037")]
    [InlineData("", "static bool Bad<T>(ReadOnlySpan<T> data)where T:unmanaged=>data.StartsWith(data);", "SHP3037")]
    public void Invalid_shapes_types_states_and_borrows_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods: methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct Row{public bool Equals(Row other)=>true;}", "SHP3037")]
    [InlineData("struct Row:IEquatable<Row>{public int[] Storage;public bool Equals(Row other)=>true;}", "SHP3057")]
    public void Equality_requires_the_nominal_contract_and_copy_elements(string types, string code)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<Row> data=[];return data.StartsWith(data)?7:0;", types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_affixes_preserve_short_circuit_and_default_equality(bool optimize)
    {
        var source = ShortCircuitSource.Replace("return data.StartsWith(ReadOnlySpan<Row>.Empty)",
            "Span<double> numbers=stackalloc double[]{double.NaN,-0.0,7};if(!numbers.StartsWith([-double.NaN,0.0])||!numbers.EndsWith([0.0,7]))return 3;return data.StartsWith(ReadOnlySpan<Row>.Empty)", StringComparison.Ordinal);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "affixes.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_unused_result_preserves_equality_panic(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("Span<Row> data=stackalloc Row[1];data.StartsWith(data);return 1;",
            "struct Row:IEquatable<Row>{public readonly bool Equals(Row other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
