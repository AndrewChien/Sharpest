using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListIndexRangeTests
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
                List<{{type}}> data=new(35);for(int i=0;i<35;i++)data.Add({{miss}});
                data[0]={{hit}};data[34]={{hit}};
                ReadOnlySpan<int> lengths=[0,1,2,3,4,7,8,9,15,16,17,33];
                for(int sample=0;sample<lengths.Length;sample++){
                    int length=lengths[sample];
                    if(data.IndexOf({{hit}},1,length)!=-1)return 1;
                    for(int position=0;position<length;position++){
                        data[position+1]={{hit}};
                        if(data.IndexOf({{hit}},1,length)!=position+1||data.IndexOf({{hit}},position+1)!=position+1)return 2;
                        data[position+1]={{miss}};
                    }
                }
                return data.IndexOf({{hit}},35)==-1&&data.IndexOf({{hit}},35,0)==-1&&data.IndexOf({{hit}})==0&&data.LastIndexOf({{hit}})==34&&data.Count==35&&data.Capacity==35?7:0;
                """), 1];
        yield return ["boundaries", Source("List<int> data=new(9){7,1,7,3,7};return data.IndexOf(7,1)==2&&data.IndexOf(7,1,2)==2&&data.IndexOf(7,1,1)==-1&&data.IndexOf(7,2,0)==-1&&data.IndexOf(7,5)==-1&&data.IndexOf(7,data.Count,0)==-1&&data.IndexOf(0,1,3)==-1?7:0;"), 1];
        yield return ["empty", Source("List<int> data=new();return data.IndexOf(0,0)==-1&&data.IndexOf(0,0,0)==-1?7:0;"), 0];
        yield return ["effective_prefix", Source("List<int> data=new(9){1,7,9};data.RemoveAt(2);if(data.IndexOf(9,0)!=-1||data.IndexOf(7,1,1)!=1)return 1;data.Clear();return data.IndexOf(7,0)==-1&&data.IndexOf(9,0,0)==-1&&data.LastIndexOf(7,-2)==-1?7:0;"), 1];
        yield return ["named_order", Source("int trace=0;List<int> data=new(){7,1,7,3};int result=Once(ref data,ref trace).IndexOf(count:Next(ref trace,2),item:Next(ref trace,7),index:Next(ref trace,1));if(result!=2||trace!=1271)return 1;trace=0;return data.IndexOf(index:Next(ref trace,2),item:Next(ref trace,7))==2&&trace==27?7:0;", members:"static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 1];
        yield return ["empty_evaluation", Source("int trace=0;List<int> data=new();int result=Once(ref data,ref trace).IndexOf(count:Next(ref trace,2,0),index:Next(ref trace,3,0),item:Next(ref trace,4,7));return result==-1&&trace==1234?7:0;", members:"static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static int Next(ref int trace,int code,int value){trace=trace*10+code;return value;}"), 0];
        yield return ["signed_zero", Source("List<double> data=new(){-0.0,1.0,0.0};return data.IndexOf(-0.0,1)==2&&data.IndexOf(0.0,0,1)==0&&data.IndexOf(0.0,1,1)==-1?7:0;"), 1];
        yield return ["equatable_wide", Source("List<Row> data=new(8){new(){Key=7,Tag=10,A=11},new(){Key=1},new(){Key=7,Tag=30,A=33},new(){Key=7,Tag=40}};Row needle=new(){Key=7,Tag=99};return data.IndexOf(needle,1)==2&&data.IndexOf(needle,2,2)==2&&data.IndexOf(needle,3,1)==3&&data.IndexOf(needle,1,1)==-1&&data[2].Tag==30&&data[2].A==33?7:0;", Row), 1];
        yield return ["nullable_fields", Source("List<Row> data=new(){new(){Key=null,Tag=10},new(){Key=7,Tag=70},new(){Key=null,Tag=30}};return data.IndexOf(new Row{Key=null},1)==2&&data.IndexOf(new Row{Key=7},1,1)==1&&data[2].Tag==30?7:0;", "struct Row:IEquatable<Row>{public int? Key;public int Tag;public readonly bool Equals(Row other)=>Key.HasValue==other.Key.HasValue&&(!Key.HasValue||Key.Value==other.Key.Value);}"), 1];
        yield return ["generic", Source("List<Key<int>> data=new(){new(){Value=1},new(){Value=7}};return Find(in data,new Key<int>{Value=7},1,1)==1?7:0;", "interface IEq<T>:IEquatable<T>{}struct Key<T>:IEq<Key<T>>{public int Value;public readonly bool Equals(Key<T> other)=>Value==other.Value;}", "static int Find<T>(in List<T> data,T value,int start,int count)where T:unmanaged,IEquatable<T> => data.IndexOf(value,start,count);"), 1];
        yield return ["record", Source("List<Row> data=new(){new(7),new(1),new(7)};return data.IndexOf(new Row(7),1)==2&&data.IndexOf(new Row(1),1,1)==1?7:0;", "readonly record struct Row(int Key):IEquatable<Row>;"), 1];
        yield return ["unit", Source("List<Unit> data=new(4){default,default,default};return data.IndexOf(default(Unit),1,2)==1&&data.IndexOf(default(Unit),2)==2&&data.IndexOf(default(Unit),3,0)==-1?7:0;", "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}"), 0];
        yield return ["readonly_and_move", Source("List<int> data=new(){7,1,7};ref readonly List<int> alias=ref data;if(alias.IndexOf(7,1)!=2||Read(in data)!=2)return 1;List<int> moved=data;moved[0]=3;return moved.IndexOf(7,0,3)==2?7:0;", members:"static int Read(in List<int> data)=>data.IndexOf(7,1,2);"), 1];
        yield return ["temporary", Source("int trace=0;int result=Make(ref trace).IndexOf(Next(ref trace),1,1);return result==1&&trace==12?7:0;", members:"static List<int> Make(ref int trace){trace=trace*10+1;return new(){1,7};}static int Next(ref int trace){trace=trace*10+2;return 7;}"), 1];
        yield return ["user_conversion", Source("List<int> data=new(){1,7};return data.IndexOf(new Needle{Value=7},1)==1&&data.IndexOf(new Needle{Value=7},0,2)==1?7:0;", "struct Needle{public int Value;public static implicit operator int(Needle value)=>value.Value;}"), 1];
        yield return ["holder", Source("Holder holder=new(){Data=new(){7,1,7}};return holder.Data.IndexOf(7,1)==2&&holder.Data.IndexOf(7,1,1)==-1?7:0;", "struct Holder{public List<int> Data;}"), 1];
        yield return ["unrelated_names", Source("Other other=default;return other.IndexOf(7,2)==7?7:0;", "struct Other{public readonly int IndexOf(int value,int index)=>value;}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Ranges_match_common_csharp_without_query_allocations(string name, string source, int allocations)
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
    [InlineData("new()", "(7,-1)")]
    [InlineData("new()", "(7,1)")]
    [InlineData("new()", "(7,int.MinValue)")]
    [InlineData("new()", "(7,0,-1)")]
    [InlineData("new()", "(7,0,1)")]
    [InlineData("new()", "(7,-1,0)")]
    [InlineData("new()", "(7,int.MaxValue,int.MaxValue)")]
    [InlineData("new(){7,1,7}", "(7,-1)")]
    [InlineData("new(){7,1,7}", "(7,4)")]
    [InlineData("new(){7,1,7}", "(7,0,-1)")]
    [InlineData("new(){7,1,7}", "(7,2,2)")]
    [InlineData("new(){7,1,7}", "(7,3,1)")]
    [InlineData("new(){7,1,7}", "(7,-1,0)")]
    [InlineData("new(){7,1,7}", "(7,1,int.MaxValue)")]
    public void Invalid_ranges_fail_including_empty_lists_and_zero_count(string list, string call)
    {
        var source = Source($"List<int> data={list};data.IndexOf{call};return 7;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("List<int> data=new();return data.IndexOf(7,startIndex:0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.IndexOf(item:7,count:0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.IndexOf(index:0,7);", "SHP3015")]
    [InlineData("List<int> data=new();return data.IndexOf(7,index:0,index:0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.IndexOf<int>(7,0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.IndexOf(7,true);", "SHP1004")]
    [InlineData("List<int> data=new();int index;return data.IndexOf(7,index);", "SHP2001")]
    [InlineData("List<int> data=new();int count;return data.IndexOf(7,0,count);", "SHP2001")]
    [InlineData("List<int> data;return data.IndexOf(7,0);", "SHP2001")]
    [InlineData("List<Other> data=new();return data.IndexOf(default(Other),0);", "SHP3015")]
    [InlineData("List<Owner> data=new();return data.IndexOf(default(Owner),0,0);", "SHP3057")]
    public void Invalid_shapes_types_contracts_and_initialization_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "struct Other{public bool Equals(Other other)=>true;}struct Owner:IEquatable<Owner>{public int[] Buffer;public bool Equals(Owner other)=>true;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("List<int> data=new();return data.IndexOf(Replace(ref data),0);")]
    [InlineData("List<int> data=new();return data.IndexOf(7,Replace(ref data));")]
    [InlineData("List<int> data=new();return data.IndexOf(7,0,Replace(ref data));")]
    [InlineData("List<int> data=new();return data.IndexOf(Consume(data),0,0);")]
    [InlineData("List<int> data=new(){7};Span<int> live=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data);int result=data.IndexOf(7,0);live[0]=1;return result;")]
    public void Source_borrow_covers_all_arguments_and_search(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, members:"static int Replace(ref List<int> data){data=new();return 0;}static int Consume(List<int> data)=>data.Count;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    private static readonly string Stateful = Source("""
        List<Key> data=new(8){new(){Value=1},new(){Value=3},new(){Value=7},new(){Value=3}};Key needle=new(){Value=3};
        if(data.IndexOf(needle,1,3)!=1||data.IndexOf(needle,2)!=3||data.IndexOf(needle,2,1)!=-1||data.IndexOf(needle,4,0)!=-1)return 1;
        for(int i=0;i<4;i++)if(data[i].Calls!=0||data[i].Value!=(i==0?1:i==2?7:3))return 2;
        return needle.Value==3&&needle.Calls==0?7:0;
        """, "struct Key:IEquatable<Key>{public int Value,Calls;public bool Equals(Key other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] buffer=new int[1];buffer[0]=Value==other.Value?1:0;Value=999;other.Value=888;return buffer[0]!=0;}}");

    private static readonly string ShortCircuit = Source("""
        List<Row> data=new(){new(){Key=9},new(){Key=3},new(){Key=9}};Row needle=new(){Key=3};
        return data.IndexOf(needle,1,1)==1&&data.IndexOf(needle,1)==1&&data.IndexOf(needle,3)==-1&&data.IndexOf(needle,0,0)==-1?7:0;
        """, "struct Row:IEquatable<Row>{public int Key;public readonly bool Equals(Row other){if(Key==9){int zero=0;return 1/zero==0;}return Key==other.Key;}}");

    [Fact]
    public void Equality_uses_fresh_snapshots_and_only_visits_the_valid_range()
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(ShortCircuit));
        foreach (var (source, allocations) in new[] { (Stateful, 5), (ShortCircuit, 1) })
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
    public async Task Native_short_range_combination_matches(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).Append(Stateful).Append(ShortCircuit).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" + string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index+1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "list-index-range.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("List<int> data=new();data.IndexOf(7,-1);")]
    [InlineData("List<int> data=new();data.IndexOf(7,0,-1);")]
    [InlineData("List<Key> data=new(){default};data.IndexOf(default(Key),0,1);")]
    public async Task Native_unused_results_preserve_range_and_equality_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", "struct Key:IEquatable<Key>{public bool Equals(Key other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "range-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
