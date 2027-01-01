using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class EquatableSequenceTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key,Tag;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = Row, string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["span", Source("Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=3,Tag=31}};ReadOnlySpan<Row> read=data;return data.IndexOf(value:new Row{Key=3,Tag=99})==1&&read.IndexOf(new Row{Key=7})==-1?7:0;"), 0];
        yield return ["two_and_three", Source("ReadOnlySpan<Row> data=[new(){Key=1},new(){Key=3},new(){Key=7}];return data.IndexOfAny(new Row{Key=7},new Row{Key=3})==1&&data.IndexOfAny(new Row{Key=9},new Row{Key=8},new Row{Key=7})==2&&data.IndexOfAny(new Row{Key=8},new Row{Key=9})==-1?7:0;"), 0];
        yield return ["candidate_view", Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=3},new(){Key=7}};ReadOnlySpan<Row> needles=[new(){Key=9},new(){Key=3}];return data.IndexOfAny(values:needles)==1&&data.IndexOfAny(ReadOnlySpan<Row>.Empty)==-1&&ReadOnlySpan<Row>.Empty.IndexOfAny(needles)==-1?7:0;"), 0];
        yield return ["overlap", Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=3},new(){Key=7}};ReadOnlySpan<Row> read=data;return read.IndexOfAny(read[1..])==1&&read.SequenceEqual(read)&&read[..2].SequenceEqual(read[..2])?7:0;"), 0];
        yield return ["sequence_values", Source("ReadOnlySpan<Row> left=[new(){Key=1,Tag=10},new(){Key=3,Tag=30}];ReadOnlySpan<Row> right=[new(){Key=1,Tag=100},new(){Key=3,Tag=300}];ReadOnlySpan<Row> different=[new(){Key=1},new(){Key=7}];return left.SequenceEqual(other:right)&&!left.SequenceEqual(different)&&!left.SequenceEqual(right[..1])&&ReadOnlySpan<Row>.Empty.SequenceEqual(ReadOnlySpan<Row>.Empty)?7:0;"), 0];
        yield return ["list", Source("List<Row> data=new(8){new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=3,Tag=31},new(){Key=7,Tag=70}};if(data.IndexOf(item:new Row{Key=3})!=1||!data.Contains(item:new Row{Key=7})||!data.Remove(item:new Row{Key=3}))return 1;return data.Count==3&&data.Capacity==8&&data[1].Tag==31&&data[2].Tag==70&&!data.Remove(new Row{Key=9})?7:0;"), 1];
        yield return ["effective_prefix", Source("List<Row> data=new(8){new(){Key=1},new(){Key=7}};data.RemoveAt(1);if(data.Contains(new Row{Key=7}))return 1;data.Clear();return data.IndexOf(default(Row))==-1&&!data.Remove(default(Row))&&data.Count==0&&data.Capacity==8?7:0;"), 1];
        yield return ["readonly_list", Source("List<Row> data=new(){new(){Key=7}};int found=Find(in data,new Row{Key=7});List<Row> moved=data;return found==0&&moved.Contains(new Row{Key=7})?7:0;", members:"static int Find(in List<Row> data,Row value)=>data.Contains(value)?data.IndexOf(value):-1;"), 1];
        yield return ["wide", Source("Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=7,Tag=70}};return data.IndexOf(new Row{Key=7})==1&&data.IndexOfAny(new Row{Key=9},new Row{Key=7})==1&&data.SequenceEqual(data)?7:0;", "struct Row:IEquatable<Row>{public long Key,Tag,A,B,C,D,E,F;public readonly bool Equals(Row other)=>Key==other.Key;}"), 0];
        yield return ["nullable_fields", Source("List<Row> data=new(){new(){Key=null,Tag=10},new(){Key=7,Tag=70}};if(!data.Contains(new Row{Key=null})||!data.Remove(new Row{Key=null}))return 1;return data.Count==1&&data[0].Tag==70&&data.IndexOf(new Row{Key=7})==0?7:0;", "struct Row:IEquatable<Row>{public int? Key;public int Tag;public readonly bool Equals(Row other)=>Key.HasValue==other.Key.HasValue&&(!Key.HasValue||Key.Value==other.Key.Value);}"), 1];
        yield return ["record", Source("Span<Row> data=stackalloc Row[]{new(1,10),new(7,70)};return data.IndexOf(new Row(7,70))==1&&data.SequenceEqual(data)?7:0;", "readonly record struct Row(int Key,int Tag):IEquatable<Row>;"), 0];
        yield return ["generic_type", Source("Span<Key<bool>> data=stackalloc Key<bool>[]{new(){Value=1},new(){Value=7}};return data.IndexOf(new Key<bool>{Value=7})==1&&data.SequenceEqual(data)?7:0;", "struct Key<T>:IEquatable<Key<T>>{public int Value;public readonly bool Equals(Key<T> other)=>Value==other.Value;}"), 0];
        yield return ["generic_method", Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7}};return Find(data,new Row{Key=7})==1?7:0;", members:"static int Find<T>(Span<T> data,T value)where T:unmanaged,IEquatable<T> => data.SequenceEqual(data)?data.IndexOf(value):-1;"), 0];
        yield return ["inherited_interface", Source("Span<Row> data=stackalloc Row[]{new(){Key=7}};return data.IndexOf(new Row{Key=7})==0?7:0;", "interface IKey<T>:IEquatable<T>{}struct Row:IKey<Row>{public int Key;public readonly bool Equals(Row other)=>Key==other.Key;}"), 0];
        yield return ["overloaded_equals", Source("Span<Row> data=stackalloc Row[]{new(){Key=7}};return data.IndexOf(new Row{Key=7})==0?7:0;", "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(int other)=>false;public readonly bool Equals(Row other)=>Key==other.Key;}"), 0];
        yield return ["named_evaluation", Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=3},new(){Key=7}};int trace=0;int found=data.IndexOfAny(value1:Next(ref trace,9),value0:Next(ref trace,3));return found==1&&trace==93?7:0;", members:"static Row Next(ref int trace,int key){trace=trace*10+key;return new(){Key=key};}"), 0];
        yield return ["slice", Source("Row[] data=[new(){Key=99},new(){Key=1},new(){Key=7},new(){Key=88}];Span<Row> slice=data.AsSpan(1,2);return slice.IndexOf(new Row{Key=7})==1&&slice.IndexOf(new Row{Key=99})==-1&&slice.SequenceEqual(slice)?7:0;"), 1];
        yield return ["empty_and_zero_size", Source("Span<Unit> data=stackalloc Unit[17];return data.IndexOf(default(Unit))==0&&data.IndexOfAny(default(Unit),default(Unit))==0&&data.SequenceEqual(data)&&ReadOnlySpan<Unit>.Empty.IndexOf(default(Unit))==-1?7:0;", "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Equatable_operations_match_common_csharp_results(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.IndexOf(default(Row));", "struct Row{public bool Equals(Row other)=>true;}", "SHP3045")]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.SequenceEqual(data)?7:0;", "struct Row{public bool Equals(Row other)=>true;}", "SHP3037")]
    [InlineData("List<Row> data=new();return data.Contains(default(Row))?7:0;", "struct Row{public bool Equals(Row other)=>true;}", "SHP3015")]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.IndexOf(default(Row));", "interface IEquatable<T>{bool Equals(T other);}struct Row:IEquatable<Row>{public bool Equals(Row other)=>true;}", "SHP3045")]
    [InlineData("List<Row> data=new();return data.IndexOf(default(Row));", "struct Row:IEquatable<int>{public bool Equals(int other)=>true;}", "SHP3015")]
    [InlineData("List<Row> data=new();return data.Remove(default(Row))?7:0;", "struct Row:IEquatable<Row>{public int[] Storage;public bool Equals(Row other)=>true;}", "SHP3057")]
    [InlineData("ReadOnlySpan<Row> data=[];return data.IndexOf(default(Row));", "struct Row:IEquatable<Row>{public int[] Storage;public bool Equals(Row other)=>true;}", "SHP3057")]
    [InlineData("ReadOnlySpan<Row> data=[];return data.SequenceEqual(data)?7:0;", "struct Row:IEquatable<Row>{public int[] Storage;public bool Equals(Row other)=>true;}", "SHP3057")]
    [InlineData("Span<Row> data=stackalloc Row[1];Row needle;return data.IndexOf(needle);", Row, "SHP2001")]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.IndexOf(item:default(Row));", Row, "SHP3045")]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.SequenceEqual(value:data)?7:0;", Row, "SHP3037")]
    [InlineData("List<Row> data=new();return data.Contains<Row>(default(Row))?7:0;", Row, "SHP3015")]
    [InlineData("List<Row> data=new();return Remove(in data)?7:0;", Row, "SHP3006")]
    public void Invalid_contracts_shapes_and_permissions_are_rejected(string body, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, types, body.Contains("Remove(in data)", StringComparison.Ordinal) ? "static bool Remove(in List<Row> data)=>data.Remove(default(Row));" : ""));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("List<Row> data=new();return data.Contains(Replace(ref data))?7:0;")]
    [InlineData("List<Row> data=new();return data.Remove(Replace(ref data))?7:0;")]
    [InlineData("Row[] data=[new(){Key=1}];ref Row held=ref data[0];int result=data.AsSpan().IndexOf(default(Row));held=new();return result;")]
    public void Source_borrow_protection_remains_enforced(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, members:"static Row Replace(ref List<Row> data){data=new();return default;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    private static readonly string StatefulSource = Source("""
        Span<Key> data=stackalloc Key[]{new(){Value=1},new(){Value=3},new(){Value=7}};
        Key needle=new(){Value=3};
        if(data.IndexOf(needle)!=1||data.IndexOfAny(new Key{Value=9},new Key{Value=7})!=2)return 1;
        if(data.IndexOfAny(new Key{Value=9},new Key{Value=8},needle)!=1)return 2;
        ReadOnlySpan<Key> needles=[new(){Value=9},new(){Value=3}];
        if(data.IndexOfAny(needles)!=1||!data.SequenceEqual(data))return 3;
        List<Key> list=new(8){new(){Value=1},new(){Value=3},new(){Value=7}};
        if(list.IndexOf(needle)!=1||!list.Contains(needle)||!list.Remove(needle))return 4;
        for(int i=0;i<3;i++)if(data[i].Calls!=0||data[i].Value!=(i==0?1:i==1?3:7))return 5;
        return needle.Value==3&&needle.Calls==0&&list.Count==2&&list[0].Value==1&&list[1].Value==7&&list[0].Calls==0&&list[1].Calls==0?7:0;
        """, "struct Key:IEquatable<Key>{public int Value,Calls;public bool Equals(Key other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] buffer=new int[1];buffer[0]=Value==other.Value?1:0;Value=999;other.Value=888;return buffer[0]!=0;}}");

    [Fact]
    public void Mutable_equality_uses_fresh_snapshots_and_preserves_resources_and_effects()
    {
        var compilation = FrontendTests.Compile(StatefulSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(28, result.AllocationCount);
        Assert.Equal(28, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        var llvm = compilation.EmitLlvm();
        var headers = Regex.Matches(llvm, @"define internal [^\r\n]*@sharpest_equatable_[^\r\n]*");
        Assert.NotEmpty(headers);
        Assert.All(headers.Cast<Match>(), header =>
        {
            Assert.DoesNotContain("memory(", header.Value);
            Assert.DoesNotContain("willreturn", header.Value);
        });
    }

    private static readonly string ShortCircuitSource = Source("""
        Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=9}};
        ReadOnlySpan<Row> needles=[new(){Key=1},new(){Key=9}];
        if(data.IndexOf(new Row{Key=1})!=0||data.IndexOfAny(new Row{Key=1},new Row{Key=9})!=0||data.IndexOfAny(needles)!=0)return 1;
        ReadOnlySpan<Row> other=[new(){Key=2},new(){Key=9}];
        if(data.SequenceEqual(other)||data.SequenceEqual(other[..1]))return 2;
        if(ReadOnlySpan<Row>.Empty.IndexOfAny(needles)!=-1||data.IndexOfAny(ReadOnlySpan<Row>.Empty)!=-1)return 3;
        return 7;
        """, "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9||other.Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}");

    [Fact]
    public void Queries_short_circuit_and_do_not_add_heap_storage()
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(ShortCircuitSource));
        var compilation = FrontendTests.Compile(ShortCircuitSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var pure = FrontendTests.Compile(Source("Span<Row> data=stackalloc Row[2];ReadOnlySpan<Row> read=data;return data.IndexOf(default(Row))==0&&data.IndexOfAny(default(Row),default(Row))==0&&data.IndexOfAny(read)==0&&data.SequenceEqual(read)?7:0;"));
        Assert.True(pure.Success, string.Join("\n", pure.Diagnostics));
        var llvm = pure.EmitLlvm();
        // Unused heap runtime definitions may remain in unoptimized module IR.
        Assert.DoesNotMatch(@"call ptr @sharpest_(?:alloc(?:_uninit)?|realloc)\(", llvm);
        var resources = pure.InterpretWithResources();
        Assert.Equal(7, resources.ExitCode);
        Assert.Equal(0, resources.AllocationCount);
        Assert.Equal(0, resources.DropCount);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_short_equatable_cases_match(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).Append(StatefulSource).Append(ShortCircuitSource).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" +
            string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index + 1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "equatable-sequences.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("index")]
    [InlineData("values")]
    [InlineData("sequence")]
    [InlineData("remove")]
    public async Task Native_unused_results_retain_equality_panic(string operation)
    {
        var body = operation switch
        {
            "index" => "ReadOnlySpan<Row> data=[new(){Key=1}];data.IndexOf(default(Row));",
            "values" => "ReadOnlySpan<Row> data=[new(){Key=1}];ReadOnlySpan<Row> needles=[default(Row)];data.IndexOfAny(needles);",
            "sequence" => "ReadOnlySpan<Row> data=[new(){Key=1}];data.SequenceEqual(data);",
            _ => "List<Row> data=new(){new(){Key=1}};data.Remove(default(Row));"
        };
        var compilation = FrontendTests.Compile(Source(body + "return 0;", "struct Row:IEquatable<Row>{public int Key;public bool Equals(Row other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "equality-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
