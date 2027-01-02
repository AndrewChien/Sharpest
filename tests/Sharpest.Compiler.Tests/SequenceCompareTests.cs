using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SequenceCompareTests
{
    private const string Row = "struct Row:IComparable<Row>{public int Key,Tag;public readonly int CompareTo(Row other)=>Key<other.Key?-17:Key>other.Key?23:0;}";
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 0, string types = "", string methods = "") =>
        [name, Source(body, types, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, low, high) in new[] {
            ("byte", "0", "byte.MaxValue"), ("sbyte", "sbyte.MinValue", "sbyte.MaxValue"),
            ("short", "short.MinValue", "short.MaxValue"), ("ushort", "0", "ushort.MaxValue"),
            ("int", "int.MinValue", "int.MaxValue"), ("uint", "0U", "uint.MaxValue"),
            ("long", "long.MinValue", "long.MaxValue"), ("ulong", "0UL", "ulong.MaxValue"),
            ("nint", "nint.MinValue", "nint.MaxValue"), ("nuint", "0", "nuint.MaxValue"),
            ("char", "'\\0'", "'\\uFFFF'"), ("bool", "false", "true") })
            yield return Case(type, $$"""ReadOnlySpan<{{type}}> a=[{{low}},{{high}}],b=[{{high}},{{low}}];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0&&a.SequenceCompareTo(a)==0?7:0;""");
        yield return Case("first_difference", "Span<int> a=stackalloc int[]{1,7,0};ReadOnlySpan<int> b=[1,3,9];return a.SequenceCompareTo(other:b)>0&&b.SequenceCompareTo(a)<0?7:0;");
        yield return Case("common_prefix", "ReadOnlySpan<int> a=[1,7],b=[1,7,9];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0?7:0;");
        yield return Case("empty", "ReadOnlySpan<int> empty=ReadOnlySpan<int>.Empty,value=[7];return empty.SequenceCompareTo(empty)==0&&empty.SequenceCompareTo(value)<0&&value.SequenceCompareTo(empty)>0?7:0;");
        yield return Case("array_other", "int[] a=[1,7],b=[1,9];return a.AsSpan().SequenceCompareTo(b)<0?7:0;", 2);
        yield return Case("mutable_other", "Span<int> a=stackalloc int[]{1,7},b=stackalloc int[]{1,9};return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0?7:0;");
        yield return Case("overlapping", "ReadOnlySpan<int> storage=[9,1,7,1,9];ReadOnlySpan<int> a=storage[1..3],b=storage[3..];return a.SequenceCompareTo(b)<0&&storage[..3].SequenceCompareTo(storage[2..])>0?7:0;");
        yield return Case("utf16_complete_units", "ReadOnlySpan<char> a=['甲','\\uD800'],b=['甲','\\uDC00'];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0?7:0;");
        yield return Case("float_default_order", "ReadOnlySpan<float> a=[-float.NaN,-0f,float.NegativeInfinity,float.Epsilon],b=[float.NaN,0f,float.NegativeInfinity,float.Epsilon];ReadOnlySpan<float> nan=[float.NaN],number=[float.NegativeInfinity];return a.SequenceCompareTo(b)==0&&nan.SequenceCompareTo(number)<0&&number.SequenceCompareTo(nan)>0?7:0;");
        yield return Case("double_default_order", "Span<double> a=stackalloc double[]{-double.NaN,-0.0,double.Epsilon};ReadOnlySpan<double> b=[double.NaN,0.0,double.PositiveInfinity],nan=[double.NaN],number=[double.NegativeInfinity];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0&&nan.SequenceCompareTo(number)<0&&number.SequenceCompareTo(nan)>0?7:0;");
        yield return Case("custom_comparison_result", "Span<Row> a=stackalloc Row[]{new(){Key=1,Tag=9},new(){Key=7,Tag=99}};ReadOnlySpan<Row> b=[new(){Key=1,Tag=8},new(){Key=9,Tag=88}];return a.SequenceCompareTo(b)==-17&&b.SequenceCompareTo(a)==23&&a.SequenceCompareTo(a)==0?7:0;", types: Row);
        yield return Case("extreme_result", "ReadOnlySpan<Row> a=[new(){Key=1}],b=[new(){Key=7}];return a.SequenceCompareTo(b)==int.MinValue&&b.SequenceCompareTo(a)==int.MaxValue?7:0;",
            types: "struct Row:IComparable<Row>{public int Key;public readonly int CompareTo(Row other)=>Key<other.Key?int.MinValue:Key>other.Key?int.MaxValue:0;}");
        yield return Case("generic", "Span<Row> a=stackalloc Row[]{new(){Key=1}},b=stackalloc Row[]{new(){Key=7}};return Compare<Row>(a,b)<0?7:0;", types: Row,
            methods: "static int Compare<T>(ReadOnlySpan<T> a,ReadOnlySpan<T> b)where T:unmanaged,IComparable<T> =>a.SequenceCompareTo(b);");
        yield return Case("zero_size", "Span<Unit> a=stackalloc Unit[2];ReadOnlySpan<Unit> b=stackalloc Unit[3];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0&&a.SequenceCompareTo(a)==0?7:0;",
            types: "struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}");
        yield return Case("temporary", "return Make().AsSpan().SequenceCompareTo([1,9])<0?7:0;", 1, methods: "static int[] Make()=>[1,7];");
        yield return Case("once_and_textual_order", "int trace=0;int result=Left(ref trace).AsSpan().SequenceCompareTo(Right(ref trace));return result<0&&trace==12?7:0;", 2,
            methods: "static int[] Left(ref int trace){trace=trace*10+1;return [1,7];}static int[] Right(ref int trace){trace=trace*10+2;return [1,9];}");
        yield return Case("empty_still_evaluates_other", "int calls=0;int result=ReadOnlySpan<int>.Empty.SequenceCompareTo(Make(ref calls));return calls==1&&result<0?7:0;", 1,
            methods: "static int[] Make(ref int calls){calls++;return [7];}");
        yield return Case("permissions_restored", "int[] a=[1,7],b=[1,9];int result=a.AsSpan().SequenceCompareTo(b);a=[3];b=[4];return result<0&&a[0]==3&&b[0]==4?7:0;", 4);
        yield return Case("conditional_and_switch", "ReadOnlySpan<int> a=[1,7];bool select=true;int key=1;return a.SequenceCompareTo(select?[1,9]:[0])<0&&a.SequenceCompareTo(key switch{1=>[1,7],_=>[0]})==0?7:0;");
        yield return Case("unrelated_extension", "return 7.SequenceCompareTo()==7?7:0;", types: "static class More{public static int SequenceCompareTo(this int value)=>value;}");
        yield return Case("user_member", "Other value=default;return value.SequenceCompareTo(7);", types: "struct Other{public int SequenceCompareTo(int value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Lexicographic_signs_and_resources_match_fixed_csharp(string name, string source, int allocations)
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
        Span<Row> a=stackalloc Row[]{new(){Key=1},new(){Key=9}};
        ReadOnlySpan<Row> b=[new(){Key=2},new(){Key=9}],empty=ReadOnlySpan<Row>.Empty;
        if(a.SequenceCompareTo(b)>=0||b.SequenceCompareTo(a)<=0)return 1;
        return empty.SequenceCompareTo(a)<0&&a.SequenceCompareTo(empty)>0&&empty.SequenceCompareTo(empty)==0?7:0;
        """, "struct Row:IComparable<Row>{public int Key;public readonly int CompareTo(Row other){if(Key==9||other.Key==9){int zero=0;return 1/zero;}return Key<other.Key?-1:Key>other.Key?1:0;}}");

    [Fact]
    public void First_difference_and_empty_windows_skip_later_comparison_effects()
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
    public void Mutable_comparison_uses_fresh_snapshots_and_preserves_its_allocations()
    {
        var source = Source("Span<Row> a=stackalloc Row[]{new(){Key=1},new(){Key=7}};ReadOnlySpan<Row> b=[new(){Key=1},new(){Key=7}];if(a.SequenceCompareTo(b)!=0||a.SequenceCompareTo(a)!=0)return 1;return a[0].Key==1&&a[1].Key==7&&a[0].Calls==0&&a[1].Calls==0&&b[0].Calls==0?7:0;",
            "struct Row:IComparable<Row>{public int Key,Calls;public int CompareTo(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero;}int[] effect=new int[1];effect[0]=Key<other.Key?-1:Key>other.Key?1:0;Key=999;other.Key=888;return effect[0];}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(4, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Enum_order_is_an_explicit_native_extension()
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<Code> a=[Code.Low],b=[Code.High];return a.SequenceCompareTo(b)<0&&b.SequenceCompareTo(a)>0&&a.SequenceCompareTo(a)==0?7:0;",
            "enum Code:ulong{Low=0,High=0x8000000000000007UL}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Mutable_and_readonly_queries_share_one_concrete_helper()
    {
        var compilation = FrontendTests.Compile(Source("Span<int> a=stackalloc int[]{1,7};ReadOnlySpan<int> read=a;return a.SequenceCompareTo(read)==0&&read.SequenceCompareTo(a)==0?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Single(compilation.Hir!.Functions, function => function.Symbol.Container == "<SequenceCompare>");
    }

    [Theory]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo();", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo(data,data);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo(value:data);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo(ref data);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo<int>(data);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];byte[] other=[1];data.SequenceCompareTo(other);", "", "SHP1004")]
    [InlineData("Span<int> data=stackalloc int[1];data.SequenceCompareTo(1);", "", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data;data.SequenceCompareTo([1]);", "", "SHP3013")]
    [InlineData("int[] data;data.AsSpan().SequenceCompareTo([1]);", "", "SHP2001")]
    [InlineData("int[] data=[1];int[] moved=data;data.AsSpan().SequenceCompareTo([1]);", "", "OWN2001")]
    [InlineData("int[] data=[1];ref int element=ref data[0];data.AsSpan().SequenceCompareTo([1]);return element;", "", "OWN2002")]
    [InlineData("int[] data=[1];data.AsSpan().SequenceCompareTo(Replace(ref data));", "static int[] Replace(ref int[] data){data=[9];return [1];}", "OWN2002")]
    [InlineData("Span<int> data=stackalloc int[]{1,7};data.Slice(0,1).SequenceCompareTo(data.Slice(1,1));", "", "OWN2002")]
    [InlineData("", "static int Bad<T>(ReadOnlySpan<T> data)where T:unmanaged=>data.SequenceCompareTo(data);", "SHP3045")]
    public void Invalid_shapes_types_states_and_borrows_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods: methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct Row{public int CompareTo(Row other)=>0;}", "SHP3045")]
    [InlineData("struct Row:IComparable<Row>{public int[] Storage;public int CompareTo(Row other)=>0;}", "SHP3057")]
    public void Comparison_requires_the_nominal_contract_and_copy_elements(string types, string code)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<Row> data=[];return data.SequenceCompareTo(data);", types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_comparison_preserves_short_circuit_and_default_order(bool optimize)
    {
        var source = ShortCircuitSource.Replace("return empty.SequenceCompareTo(a)",
            "ReadOnlySpan<double> nan=[double.NaN],number=[double.NegativeInfinity],zero=[-0.0],positive=[0.0];if(nan.SequenceCompareTo(number)>=0||number.SequenceCompareTo(nan)<=0||zero.SequenceCompareTo(positive)!=0)return 3;ReadOnlySpan<ulong> high=[ulong.MaxValue],low=[0UL];if(high.SequenceCompareTo(low)<=0)return 4;return empty.SequenceCompareTo(a)", StringComparison.Ordinal);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sequence-compare.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_unused_result_preserves_comparison_panic(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("Span<Row> data=stackalloc Row[1];data.SequenceCompareTo(data);return 1;",
            "struct Row:IComparable<Row>{public readonly int CompareTo(Row other){int zero=0;return 1/zero;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
