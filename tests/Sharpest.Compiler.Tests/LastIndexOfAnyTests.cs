using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LastIndexOfAnyTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key,Tag;public long A,B,C,D;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = "", string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, miss, hit) in new[] {
            ("byte", "1", "byte.MaxValue"), ("sbyte", "1", "sbyte.MinValue"),
            ("short", "1", "short.MinValue"), ("ushort", "1", "ushort.MaxValue"),
            ("char", "'a'", "'\\ud800'"), ("bool", "false", "true"),
            ("int", "1", "int.MinValue"), ("uint", "1", "uint.MaxValue"),
            ("long", "1", "long.MinValue"), ("ulong", "1", "ulong.MaxValue"),
            ("nint", "1", "nint.MinValue"), ("nuint", "1", "nuint.MaxValue"),
            ("float", "1f", "float.NaN"), ("double", "1.0", "double.NaN") })
            yield return [type, Source($$"""
                Span<{{type}}> storage=stackalloc {{type}}[35];
                ReadOnlySpan<{{type}}> needles=[{{hit}},{{hit}}];
                for(int length=0;length<=33;length++){
                    Span<{{type}}> data=storage.Slice(1,length);data.Fill({{miss}});
                    if(data.LastIndexOfAny({{hit}},{{hit}})!=-1||data.LastIndexOfAny(needles)!=-1)return 1;
                    if(data.LastIndexOfAny(ReadOnlySpan<{{type}}>.Empty)!=-1)return 2;
                    for(int position=0;position<length;position++){
                        data[position]={{hit}};ReadOnlySpan<{{type}}> read=data;
                        if(data.LastIndexOfAny({{hit}},{{hit}})!=position||read.LastIndexOfAny({{hit}},{{hit}},{{hit}})!=position)return 3;
                        if(read.LastIndexOfAny(values:needles)!=position||read.IndexOfAny(needles)!=0||read.LastIndexOf({{hit}})!=position)return 4;
                    }
                }
                return 7;
                """), 0];
        yield return ["candidate_order", Source("ReadOnlySpan<int> data=[1,3,5,7,9];ReadOnlySpan<int> first=[9,1,7],second=[1,7,9];return data.LastIndexOfAny(9,1)==4&&data.LastIndexOfAny(9,1,7)==4&&data.LastIndexOfAny(first)==4&&data.LastIndexOfAny(second)==4&&data.IndexOfAny(first)==0?7:0;"), 0];
        yield return ["slices", Source("int[] storage=[7,1,7,3,9];ReadOnlySpan<int> data=storage.AsSpan(1,3);ReadOnlySpan<int> needles=[9,7];return data.LastIndexOfAny(9,7)==1&&data.LastIndexOfAny(9,9,9)==-1&&data.LastIndexOfAny(needles)==1&&data[..1].LastIndexOfAny(needles)==-1?7:0;"), 1];
        yield return ["overlap", Source("ReadOnlySpan<int> data=[1,3,7];return data.LastIndexOfAny(data[1..])==2&&data[..2].LastIndexOfAny(data[1..])==1?7:0;"), 0];
        yield return ["named_order", Source("int trace=0;ReadOnlySpan<int> data=[1,3,7];int two=data.LastIndexOfAny(value1:Next(ref trace,3),value0:Next(ref trace,7));if(two!=2||trace!=37)return 1;trace=0;int three=data.LastIndexOfAny(value2:Next(ref trace,9),value0:Next(ref trace,7),value1:Next(ref trace,3));return three==2&&trace==973?7:0;", members:"static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 0];
        yield return ["empty_evaluation", Source("int trace=0;int result=ReadOnlySpan<int>.Empty.LastIndexOfAny(Next(ref trace,1),Next(ref trace,2),Next(ref trace,3));return result==-1&&trace==123&&ReadOnlySpan<int>.Empty.LastIndexOfAny(Get(ref trace))==-1&&trace==1234?7:0;", members:"static int Next(ref int trace,int value){trace=trace*10+value;return value;}static ReadOnlySpan<int> Get(ref int trace){trace=trace*10+4;return[7];}"), 0];
        yield return ["receiver_then_empty_values", Source("int trace=0;return Get(ref trace).LastIndexOfAny(Empty(ref trace))==-1&&trace==12?7:0;", members:"static ReadOnlySpan<int> Get(ref int trace){trace=trace*10+1;return[7];}static ReadOnlySpan<int> Empty(ref int trace){trace=trace*10+2;return[];}"), 0];
        yield return ["signed_zero", Source("ReadOnlySpan<double> data=[-0.0,1.0,0.0];ReadOnlySpan<double> needles=[-0.0];return data.LastIndexOfAny(2.0,-0.0)==2&&data.LastIndexOfAny(2.0,3.0,-0.0)==2&&data.LastIndexOfAny(needles)==2?7:0;"), 0];
        yield return ["list_prefix", Source("List<int> data=new(9){1,7,9};data.RemoveAt(2);Span<int> view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data);return view.LastIndexOfAny(9,9)==-1&&view.LastIndexOfAny([9,9])==-1&&view.LastIndexOfAny(1,7)==1&&data.Count==2&&data.Capacity==9?7:0;"), 1];
        yield return ["temporary_and_release", Source("int[] data=[1,7],needles=[7];int result=data.AsSpan().LastIndexOfAny(needles);data=[3];needles=[4];return result==1&&data[0]==3&&needles[0]==4&&Make().AsSpan().LastIndexOfAny(new int[]{7})==1?7:0;", members:"static int[] Make()=>[1,7];"), 6];
        yield return ["equatable", Source("Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=7,Tag=70}};ReadOnlySpan<Row> needles=[new(){Key=7,Tag=99},new(){Key=1}];return data.LastIndexOfAny(new Row{Key=7},new Row{Key=1})==2&&data.LastIndexOfAny(new Row{Key=9},new Row{Key=8},new Row{Key=3})==1&&data.LastIndexOfAny(needles)==2&&data.IndexOfAny(needles)==0&&data[2].Tag==70?7:0;", Row), 0];
        yield return ["nullable_fields", Source("Row[] data=[new(){Key=1,Tag=null},new(){Key=7,Tag=70}],needles=[new(){Key=7,Tag=99}];ReadOnlySpan<Row> read=data;return read.LastIndexOfAny(needles)==1&&read.LastIndexOfAny(default(Row),new Row{Key=7})==1&&data[1].Tag==70?7:0;", "struct Row:IEquatable<Row>{public int Key;public int? Tag;public readonly bool Equals(Row other)=>Key==other.Key;}"), 2];
        yield return ["generic", Source("Span<Row<int>> data=stackalloc Row<int>[]{new(){Key=1},new(){Key=7}};ReadOnlySpan<Row<int>> needles=[new(){Key=7}];return Search(data,needles)==1?7:0;", "interface IEq<T>:IEquatable<T>{}struct Row<T>:IEq<Row<T>>{public int Key;public readonly bool Equals(Row<T> other)=>Key==other.Key;}", "static int Search<T>(Span<T> data,ReadOnlySpan<T> values)where T:unmanaged,IEquatable<T> => data.LastIndexOfAny(values);"), 0];
        yield return ["record", Source("ReadOnlySpan<Row> data=[new(1),new(7),new(1)];return data.LastIndexOfAny(new Row(7),new Row(1))==2&&data.LastIndexOfAny([new Row(7)])==1?7:0;", "readonly record struct Row(int Key):IEquatable<Row>;"), 0];
        yield return ["unit_and_nonreflexive", Source("ReadOnlySpan<Unit> data=stackalloc Unit[17];ReadOnlySpan<Unit> needles=stackalloc Unit[2];ReadOnlySpan<Never> never=stackalloc Never[2];return data.LastIndexOfAny(default(Unit),default(Unit))==16&&data.LastIndexOfAny(needles)==16&&data.LastIndexOfAny(ReadOnlySpan<Unit>.Empty)==-1&&never.LastIndexOfAny(never)==-1?7:0;", "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}struct Never:IEquatable<Never>{public readonly bool Equals(Never other)=>false;}"), 0];
        yield return ["bit_intrinsics", Source("ReadOnlySpan<int> data=[1,3,7];uint mask=8;return data.LastIndexOfAny([3,7])==2&&data.IndexOfAny([3,7])==1&&System.Numerics.BitOperations.LeadingZeroCount(mask)==28&&System.Numerics.BitOperations.TrailingZeroCount(mask)==3?7:0;"), 0];
        yield return ["user_names", Source("Other other=default;int[] data=[7];return other.LastIndexOfAny(7)==7&&data.LastIndexOfAny(7)==0?7:0;", "struct Other{public readonly int LastIndexOfAny(int value)=>value;}static class Extensions{public static int LastIndexOfAny(this int[] data,int value)=>data[0]==value?0:-1;}"), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_common_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny();", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(1);", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(1,2,3,4);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(1,2,true);", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(value1:1,value1:2);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(value2:1,value0:2);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(value1:1,2);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(value:[1]);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];int value=1;return data.LastIndexOfAny(ref value,value);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny<int>(1,2);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[];return data.LastIndexOfAny(new long[]{1});", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data;return data.LastIndexOfAny(1,2);", "SHP3013")]
    [InlineData("ReadOnlySpan<int> data=[];int value;return data.LastIndexOfAny(1,2,value);", "SHP2001")]
    [InlineData("ReadOnlySpan<int> data=[];ReadOnlySpan<int> values;return data.LastIndexOfAny(values);", "SHP3013")]
    [InlineData("ReadOnlySpan<Other> data=[];return data.LastIndexOfAny(default(Other),default(Other));", "SHP3045")]
    [InlineData("ReadOnlySpan<Owner> data=[];return data.LastIndexOfAny(default(Owner),default(Owner));", "SHP3057")]
    public void Invalid_shapes_types_contracts_and_initialization_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "struct Other{public bool Equals(Other value)=>true;}struct Owner:IEquatable<Owner>{public int[] Values;public bool Equals(Owner value)=>true;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("int[] data=[7];return data.AsSpan().LastIndexOfAny(1,Change(ref data));")]
    [InlineData("int[] data=[7];return data.AsSpan().LastIndexOfAny(1,2,Change(ref data));")]
    [InlineData("int[] data=[7];return data.AsSpan().LastIndexOfAny(Replace(ref data));")]
    [InlineData("int[] data=[7],needles=[7];ReadOnlySpan<int> values=needles;int result=data.AsSpan().LastIndexOfAny(values);Consume(needles);return values[0]+result;")]
    public void Both_sources_remain_protected(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, members:"static int Change(ref int[] data){data=[1];return 1;}static int[] Replace(ref int[] data){data=[1];return[7];}static void Consume(int[] data){}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Reverse_lir_reads_require_both_sources_and_all_needles(int missing)
    {
        var location = new SourceLocation("last-any.sp", 1, 1);
        var type = new SpanTypeSymbol(TypeSymbol.Int, true);
        var source = new Slot(0, "source", type, location);
        var values = new Slot(1, "values", type, location);
        var third = new Slot(2, "third", TypeSymbol.Int, location);
        var result = new Slot(3, "result", TypeSymbol.Int, location);
        var main = new FunctionSymbol(0, "Main", "Program", TypeSymbol.Int, [], location);
        var block = new LirBlock(0) { Terminator = new LirReturn(Operand.Int(0), location) };
        foreach (var slot in new[] { source, values, third }.Where(slot => slot.Id != missing)) block.Instructions.Add(new LirDefault(slot, location));
        block.Instructions.Add(missing == 2
            ? new LirIndexOfAny(result, new(source, []), Operand.Int(0), Operand.Int(1), location, Operand.From(third), Reverse: true)
            : new LirIndexOfAnyValues(result, new(source, []), new(values, []), location, Reverse: true));
        var diagnostics = new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main, [source, values, third, result], [block])], main, []), diagnostics);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Code == "SHP2001");
    }

    private static readonly string Stateful = Source("""
        Span<Key> data=stackalloc Key[]{new(){Value=1},new(){Value=3},new(){Value=7}};
        Key needle=new(){Value=3};ReadOnlySpan<Key> values=[new(){Value=9},needle];
        if(data.LastIndexOfAny(new Key{Value=9},needle)!=1||data.LastIndexOfAny(new Key{Value=9},new Key{Value=8},needle)!=1||data.LastIndexOfAny(values)!=1)return 1;
        for(int i=0;i<3;i++)if(data[i].Calls!=0||data[i].Value!=(i==0?1:i==1?3:7))return 2;
        return needle.Value==3&&needle.Calls==0&&values[0].Value==9&&values[1].Calls==0?7:0;
        """, "struct Key:IEquatable<Key>{public int Value,Calls;public bool Equals(Key other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] buffer=new int[1];buffer[0]=Value==other.Value?1:0;Value=999;other.Value=888;return buffer[0]!=0;}}");

    private static readonly string ShortCircuit = Source("""
        ReadOnlySpan<Row> data=[new(){Key=9},new(){Key=7}],values=[new(){Key=7},new(){Key=9}];
        if(data.LastIndexOfAny(new Row{Key=7},new Row{Key=9})!=1||data.LastIndexOfAny(new Row{Key=7},new Row{Key=9},new Row{Key=9})!=1)return 1;
        return data.LastIndexOfAny(values)==1&&data.LastIndexOfAny(ReadOnlySpan<Row>.Empty)==-1&&ReadOnlySpan<Row>.Empty.LastIndexOfAny(values)==-1?7:0;
        """, "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9||other.Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}");

    [Fact]
    public void Fresh_snapshots_preserve_side_effects_and_reverse_short_circuit()
    {
        foreach (var (source, allocations) in new[] { (Stateful, 14), (ShortCircuit, 0) })
        {
            var compilation = FrontendTests.Compile(source);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(allocations, result.AllocationCount);
            Assert.Equal(allocations, result.DropCount);
            var headers = Regex.Matches(compilation.EmitLlvm(), @"define internal [^\r\n]*@sharpest_equatable_[^\r\n]*");
            Assert.NotEmpty(headers);
            Assert.All(headers.Cast<Match>(), header =>
            {
                Assert.DoesNotContain("memory(", header.Value);
                Assert.DoesNotContain("willreturn", header.Value);
            });
        }
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_combination_matches(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).Append(Stateful).Append(ShortCircuit).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" + string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index+1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "last-index-of-any.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("data.LastIndexOfAny(default(Key),default(Key));")]
    [InlineData("data.LastIndexOfAny(default(Key),default(Key),default(Key));")]
    [InlineData("data.LastIndexOfAny(data);")]
    public async Task Native_unused_results_retain_user_equality_panic(string query)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<Key> data=[default(Key)];" + query + "return 0;", "struct Key:IEquatable<Key>{public bool Equals(Key other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "last-any-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
