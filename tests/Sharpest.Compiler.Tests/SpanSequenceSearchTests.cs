using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanSequenceSearchTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key,Tag;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 0, string types = "", string methods = "") =>
        [name, Source(body, types, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("overlapping_matches", "ReadOnlySpan<int> data=[1,2,1,2,1];ReadOnlySpan<int> value=[1,2,1];return data.IndexOf(value)==0&&data.LastIndexOf(value:value)==2?7:0;");
        yield return Case("fallback", "Span<int> data=stackalloc int[]{1,2,1,7,1,7};return data.IndexOf([1,7])==2&&data.LastIndexOf([1,7])==4?7:0;");
        yield return Case("partial_tail", "ReadOnlySpan<int> data=[1,7,1];return data.IndexOf([1,7])==0&&data.LastIndexOf([1,7])==0?7:0;");
        yield return Case("missing", "ReadOnlySpan<int> data=[1,2,1];return data.IndexOf([7,9])==-1&&data.LastIndexOf([1,9])==-1?7:0;");
        yield return Case("empty", "ReadOnlySpan<int> data=[1,7],empty=ReadOnlySpan<int>.Empty;return data.IndexOf(empty)==0&&data.LastIndexOf(empty)==2&&empty.IndexOf(empty)==0&&empty.LastIndexOf(empty)==0&&empty.IndexOf(data)==-1&&empty.LastIndexOf(data)==-1?7:0;");
        yield return Case("longer", "ReadOnlySpan<int> data=[1];return data.IndexOf([1,7])==-1&&data.LastIndexOf([1,7])==-1?7:0;");
        yield return Case("equal_lengths", "ReadOnlySpan<int> data=[1,7];return data.IndexOf(data)==0&&data.LastIndexOf(data)==0&&data.IndexOf([7,1])==-1&&data.LastIndexOf([7,1])==-1?7:0;");
        yield return Case("one_element", "Span<int> data=stackalloc int[]{1,7,7};ReadOnlySpan<int> value=[7];return data.IndexOf(value)==data.IndexOf(7)&&data.LastIndexOf(value)==data.LastIndexOf(7)&&data.IndexOf(value)==1&&data.LastIndexOf(value)==2?7:0;");
        yield return Case("array_value", "int[] data=[1,7,1,7],value=[1,7];return data.AsSpan().IndexOf(value)==0&&data.AsSpan().LastIndexOf(value)==2?7:0;", 2);
        yield return Case("mutable_value", "Span<int> data=stackalloc int[]{1,7,1,7};Span<int> value=stackalloc int[]{1,7};return data.IndexOf(value)==0&&data.LastIndexOf(value)==2?7:0;");
        yield return Case("slices", "ReadOnlySpan<int> storage=[9,1,2,1,2,9];ReadOnlySpan<int> data=storage[1..5];return data.IndexOf(data[..2])==0&&data.LastIndexOf(data[..2])==2&&data[1..].IndexOf([1,2])==1?7:0;");
        yield return Case("byte", "Span<byte> data=stackalloc byte[]{255,0,128,255,0,128};ReadOnlySpan<byte> value=[255,0,128];return data.IndexOf(value)==0&&data.LastIndexOf(value)==3?7:0;");
        yield return Case("utf16", "ReadOnlySpan<char> data=['甲','\0','\uD800','甲','\0','\uD800'];return data.IndexOf(['\0','\uD800'])==1&&data.LastIndexOf(['\0','\uD800'])==4?7:0;");
        yield return Case("wide_integer", "ReadOnlySpan<ulong> data=[ulong.MaxValue,0x8000000000000007UL,ulong.MaxValue,0x8000000000000007UL];return data.IndexOf([ulong.MaxValue,0x8000000000000007UL])==0&&data.LastIndexOf([ulong.MaxValue,0x8000000000000007UL])==2?7:0;");
        yield return Case("bool", "ReadOnlySpan<bool> data=[true,false,true,false];return data.IndexOf([true,false])==0&&data.LastIndexOf([true,false])==2?7:0;");
        yield return Case("float", "Span<float> data=stackalloc float[]{float.NaN,-0f,1,-float.NaN,0f};return data.IndexOf([-float.NaN,0f])==0&&data.LastIndexOf([float.NaN,-0f])==3?7:0;");
        yield return Case("double", "ReadOnlySpan<double> data=[-double.NaN,-0.0,double.Epsilon,double.NaN,0.0];return data.IndexOf([double.NaN,0.0])==0&&data.LastIndexOf([-double.NaN,-0.0])==3?7:0;");
        yield return Case("equatable", "Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=7,Tag=70},new(){Key=1,Tag=100},new(){Key=7,Tag=700}};ReadOnlySpan<Row> value=[new(){Key=1,Tag=9},new(){Key=7,Tag=99}];return data.IndexOf(value)==0&&data.LastIndexOf(value)==2?7:0;", types: Row);
        yield return Case("zero_size", "Span<Unit> data=stackalloc Unit[3];ReadOnlySpan<Unit> value=stackalloc Unit[2];return data.IndexOf(value)==0&&data.LastIndexOf(value)==1&&value.IndexOf(data)==-1&&value.LastIndexOf(data)==-1?7:0;",
            types: "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}");
        yield return Case("generic", "Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7},new(){Key=1},new(){Key=7}};ReadOnlySpan<Row> value=[new(){Key=1},new(){Key=7}];return Match<Row>(data,value)?7:0;", types: Row,
            methods: "static bool Match<T>(ReadOnlySpan<T> data,ReadOnlySpan<T> value)where T:unmanaged,IEquatable<T> =>data.IndexOf(value)==0&&data.LastIndexOf(value)==2;");
        yield return Case("temporary", "return Make().AsSpan().LastIndexOf([1,7])==2?7:0;", 1, methods: "static int[] Make()=>[1,7,1,7];");
        yield return Case("evaluation_order", "int trace=0;int first=Data(ref trace,1).AsSpan().IndexOf(Value(ref trace,2));int last=Data(ref trace,3).AsSpan().LastIndexOf(Value(ref trace,4));return first==0&&last==2&&trace==1234?7:0;", 4,
            methods: "static int[] Data(ref int trace,int n){trace=trace*10+n;return [1,7,1,7];}static int[] Value(ref int trace,int n){trace=trace*10+n;return [1,7];}");
        yield return Case("empty_source_evaluates_value", "int calls=0;int found=ReadOnlySpan<int>.Empty.LastIndexOf(Value(ref calls));return calls==1&&found==-1?7:0;", 1,
            methods: "static int[] Value(ref int calls){calls++;return [7];}");
        yield return Case("empty_value_evaluated", "int calls=0;ReadOnlySpan<int> data=[1,7];int first=data.IndexOf(Value(ref calls));int last=data.LastIndexOf(Value(ref calls));return calls==2&&first==0&&last==2?7:0;",
            methods: "static int[] Value(ref int calls){calls++;return [];}");
        yield return Case("permissions_restored", "int[] data=[1,7],value=[1,7];int found=data.AsSpan().IndexOf(value);data=[9];value=[8];return found==0&&data[0]==9&&value[0]==8?7:0;", 4);
        yield return Case("scalar_preserved", "ReadOnlySpan<int> data=[0,7,7];byte value=7;return data.IndexOf(value)==1&&data.LastIndexOf(value)==2&&data.IndexOf(default(int))==0&&data.Contains(default)?7:0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Searches_match_fixed_csharp_without_intermediate_storage(string name, string source, int allocations)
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

    [Fact]
    public void Conditional_and_switch_collection_arguments_keep_the_view_target()
    {
        var source = Source("ReadOnlySpan<int> data=[1,7,1,7];bool select=true;if(data.IndexOf(select?[1,7]:[9])!=0)return 1;int key=2;if(data.LastIndexOf(key switch{2=>[1,7],_=>[9]})!=2)return 2;return 7;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static string Boundaries(string type) => Source($$"""
        Span<{{type}}> storage=stackalloc {{type}}[16];
        for(int length=0;length<=12;length++){
            Span<{{type}}> writable=storage.Slice(1,length);
            for(int i=0;i<length;i++)writable[i]=({{type}})(i%3);
            ReadOnlySpan<{{type}}> data=writable;
            for(int size=0;size<=5;size++){
                Span<{{type}}> pattern=stackalloc {{type}}[size];
                for(int i=0;i<size;i++)pattern[i]=({{type}})(i%3);
                int first=size==0?0:length>=size?0:-1;
                int last=size==0?length:length>=size?((length-size)/3)*3:-1;
                if(data.IndexOf(pattern)!=first||data.LastIndexOf(pattern)!=last)return 1;
                if(size>0){pattern[size-1]=({{type}})9;if(data.IndexOf(pattern)!=-1||data.LastIndexOf(pattern)!=-1)return 2;}
            }
        }
        return 7;
        """);

    [Theory] [InlineData("byte")] [InlineData("int")]
    public void Short_lengths_offsets_and_repeated_candidates_respect_windows(string type)
    {
        var source = Boundaries(type);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static readonly string ShortCircuitSource = Source("""
        Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=2},new(){Key=9},new(){Key=1},new(){Key=2},new(){Key=9}};
        ReadOnlySpan<Row> value=[new(){Key=1},new(){Key=7},new(){Key=9}];
        if(data.IndexOf(value)!=-1||data.LastIndexOf(value)!=-1)return 1;
        if(value.IndexOf(data)!=-1||value.LastIndexOf(data)!=-1)return 2;
        return data.IndexOf(ReadOnlySpan<Row>.Empty)==0&&data.LastIndexOf(ReadOnlySpan<Row>.Empty)==6?7:0;
        """, "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9&&other.Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}");

    [Fact]
    public void Length_guards_and_tail_mismatch_preserve_short_circuit()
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
    public void Mutable_equality_uses_fresh_snapshots_and_preserves_effects()
    {
        var source = Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=2},new(){Key=1},new(){Key=7}};ReadOnlySpan<Row> value=[new(){Key=1},new(){Key=7}];if(data.IndexOf(value)!=2||data.LastIndexOf(value)!=2)return 1;return data[0].Key==1&&data[1].Key==2&&data[2].Key==1&&data[3].Key==7&&data[0].Calls==0&&value[0].Calls==0?7:0;",
            "struct Row:IEquatable<Row>{public int Key,Calls;public bool Equals(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] effect=new int[1];effect[0]=Key==other.Key?1:0;Key=999;other.Key=888;return effect[0]!=0;}}");
        // The fixed C# reference reuses mutable equality state; Sharpest keeps fresh snapshots.
        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>(error.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(7, result.AllocationCount);
        Assert.Equal(7, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData("IndexOf", "default")] [InlineData("LastIndexOf", "default")]
    [InlineData("IndexOf", "new()")] [InlineData("LastIndexOf", "new()")]
    public void Untyped_values_cannot_silently_choose_an_overload(string query, string value)
    {
        var source = Source($"ReadOnlySpan<int> data=[0,7];return data.{query}({value});");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Contains("CS0121", error.Message);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3054");
    }

    [Theory]
    [InlineData("ReadOnlySpan<int> data=[1];data.IndexOf(values:data);", "", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];data.LastIndexOf<int>(data);", "", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];byte[] value=[1];data.IndexOf(value);", "", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data=[1];List<int> value=new(){1};data.LastIndexOf(value);", "", "SHP1004")]
    [InlineData("int[] data;data.AsSpan().IndexOf([1]);", "", "SHP2001")]
    [InlineData("int[] data=[1];int[] moved=data;data.AsSpan().LastIndexOf([1]);", "", "OWN2001")]
    [InlineData("int[] data=[1];ref int element=ref data[0];data.AsSpan().IndexOf([1]);return element;", "", "OWN2002")]
    [InlineData("int[] data=[1];data.AsSpan().LastIndexOf(Replace(ref data));", "static int[] Replace(ref int[] data){data=[9];return [1];}", "OWN2002")]
    [InlineData("Span<int> data=stackalloc int[]{1,7};data.Slice(0,1).IndexOf(data.Slice(1,1));", "", "OWN2002")]
    [InlineData("", "static int Bad<T>(ReadOnlySpan<T> data)where T:unmanaged=>data.IndexOf(data);", "SHP3045")]
    public void Invalid_shapes_types_states_and_borrows_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods: methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_searches_preserve_bounds_and_default_equality(bool optimize)
    {
        var source = ShortCircuitSource.Replace("return data.IndexOf(ReadOnlySpan<Row>.Empty)",
            "Span<double> numbers=stackalloc double[]{double.NaN,-0.0,1,-double.NaN,0.0};if(numbers.IndexOf([-double.NaN,0.0])!=0||numbers.LastIndexOf([double.NaN,-0.0])!=3)return 3;return data.IndexOf(ReadOnlySpan<Row>.Empty)", StringComparison.Ordinal);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sequence-search.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_unused_result_preserves_tail_equality_panic(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=9}};ReadOnlySpan<Row> value=[new(){Key=1},new(){Key=9}];data.IndexOf(value);return 1;",
            "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
