using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListBinarySearchRangeTests
{
    private const string Descending = "struct Descending:IComparer<int>{public readonly int Compare(int x,int y)=>x>y?int.MinValue:x<y?int.MaxValue:0;}";
    private static string Source(string body, string types = "", string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, low, middle, high, missing) in new[] {
            ("byte", "0", "128", "byte.MaxValue", "129"), ("sbyte", "sbyte.MinValue", "0", "sbyte.MaxValue", "1"),
            ("short", "short.MinValue", "0", "short.MaxValue", "1"), ("ushort", "0", "32768", "ushort.MaxValue", "32769"),
            ("char", "'\\0'", "'\\ud800'", "'\\uffff'", "'\\ud801'"),
            ("int", "int.MinValue", "0", "int.MaxValue", "1"), ("uint", "0", "2147483648u", "uint.MaxValue", "2147483649u"),
            ("long", "long.MinValue", "0", "long.MaxValue", "1"), ("ulong", "0", "9223372036854775808ul", "ulong.MaxValue", "9223372036854775809ul"),
            ("nint", "nint.MinValue", "0", "nint.MaxValue", "1"), ("nuint", "0", "(nuint)9223372036854775808ul", "nuint.MaxValue", "(nuint)9223372036854775809ul"),
            ("float", "float.NegativeInfinity", "-0.0f", "float.PositiveInfinity", "1f"),
            ("double", "double.NegativeInfinity", "-0.0", "double.PositiveInfinity", "1.0") })
            yield return [type, Source($$"""
                List<{{type}}> data=new(9){ {{low}},{{low}},{{middle}},{{high}},{{high}} };
                if(data.BinarySearch(1,3,{{low}},null)!=1||data.BinarySearch(1,3,{{middle}},default)!=2||data.BinarySearch(1,3,{{high}},null)!=3)return 1;
                if(data.BinarySearch(1,3,{{missing}},null)!=~3||data.BinarySearch(2,2,{{low}},null)!=~2)return 2;
                if(data.BinarySearch(2,0,{{middle}},null)!=~2||data.BinarySearch(5,0,{{middle}},default)!=~5)return 3;
                return data.Count==5&&data.Capacity==9?7:0;
                """), 1];
        yield return ["bool", Source("List<bool> data=new(){false,false,true,true};return data.BinarySearch(1,2,false,null)==1&&data.BinarySearch(1,2,true,null)==2&&data.BinarySearch(2,1,false,null)==~2?7:0;"), 1];
        yield return ["nan_and_zero", Source("List<double> data=new(9){double.NaN,double.NaN,-0.0,0.0,double.PositiveInfinity};int zero=data.BinarySearch(1,3,0.0,null);return data.BinarySearch(1,1,-double.NaN,null)==1&&zero>=2&&zero<=3&&data.BinarySearch(2,2,double.NaN,null)==~2&&data.BinarySearch(1,3,1.0,null)==~4?7:0;"), 1];
        yield return ["descending", Source("List<int> data=new(9){99,9,7,3,-99};Descending c=default;return data.BinarySearch(1,3,7,c)==2&&data.BinarySearch(1,3,8,c)==~2&&data.BinarySearch(1,3,10,c)==~1&&data.BinarySearch(1,3,0,c)==~4&&data.BinarySearch(5,0,0,c)==~5?7:0;", Descending), 1];
        yield return ["effective_prefix", Source("List<int> data=new(9){1,3,7,99};data.RemoveAt(3);if(data.BinarySearch(1,2,99,null)!=~3)return 1;data.Clear();return data.BinarySearch(0,0,7,null)==~0&&data.Count==0&&data.Capacity==9?7:0;"), 1];
        yield return ["empty", Source("List<int> data=new();return data.BinarySearch(0,0,7,null)==~0&&data.BinarySearch(item:7,comparer:default)==~0?7:0;"), 0];
        yield return ["named_order", Source("int trace=0;List<int> data=new(){1,3,7};int result=Once(ref data,ref trace).BinarySearch(comparer:NextOrder(ref trace),item:Next(ref trace,3,3),index:Next(ref trace,4,1),count:Next(ref trace,5,2));return result==1&&trace==12345?7:0;", "struct Order:IComparer<int>{public readonly int Compare(int x,int y)=>x<y?-1:x>y?1:0;}", "static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static int Next(ref int trace,int code,int value){trace=trace*10+code;return value;}static Order NextOrder(ref int trace){trace=trace*10+2;return default;}"), 1];
        yield return ["argument_snapshots", Source("List<int> data=new(){1,3,7};int index=1;int found=data.BinarySearch(index,Next(ref index),3,null);return found==1&&index==0?7:0;", members:"static int Next(ref int index){index=0;return 2;}"), 1];
        yield return ["default_literal_order", Source("int trace=0;List<int> data=new(){1,3,7};int result=data.BinarySearch(comparer:(null),count:Next(ref trace,1,2),item:Next(ref trace,2,3),index:Next(ref trace,3,1));return result==1&&trace==123&&data.BinarySearch(comparer:default,item:3)==1&&data.BinarySearch(7,null)==2?7:0;", members:"static int Next(ref int trace,int code,int value){trace=trace*10+code;return value;}"), 1];
        yield return ["empty_arguments", Source("int trace=0;List<int> data=new();int result=data.BinarySearch(Next(ref trace,1,0),Next(ref trace,2,0),Next(ref trace,3,7),NextOrder(ref trace));return result==~0&&trace==1234?7:0;", "struct Order:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}", "static int Next(ref int trace,int code,int value){trace=trace*10+code;return value;}static Order NextOrder(ref int trace){trace=trace*10+4;return default;}"), 0];
        yield return ["comparable", Source("List<Row> data=new(5){new(){Key=99},new(){Key=1,Tag=11},new(){Key=3,Tag=33},new(){Key=7,Tag=77},new(){Key=-99}};return data.BinarySearch(1,3,new Row{Key=3},null)==2&&data.BinarySearch(1,3,new Row{Key=5},default)==~3&&data[2].Tag==33?7:0;", "struct Row:IComparable<Row>{public int Key;public long Tag,A,B,C,D;public readonly int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"), 1];
        yield return ["nullable_fields", Source("List<Row> data=new(){new(){Key=99},new(){Key=null},new(){Key=1},new(){Key=3}};return data.BinarySearch(1,3,new Row{Key=null},null)==1&&data.BinarySearch(1,3,new Row{Key=2},null)==~3?7:0;", "struct Row:IComparable<Row>{public int? Key;public readonly int CompareTo(Row other)=>!Key.HasValue?other.Key.HasValue?-1:0:!other.Key.HasValue?1:Key.Value<other.Key.Value?-1:Key.Value>other.Key.Value?1:0;}"), 1];
        yield return ["nullable_comparer", Source("List<int?> data=new(){99,null,1,3};return data.BinarySearch(1,3,null,default(Order))==1&&data.BinarySearch(1,3,2,default(Order))==~3?7:0;", "struct Order:IComparer<int?>{public readonly int Compare(int? x,int? y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0;}"), 1];
        yield return ["generic", Source("List<Key<int>> data=new(){new(){Value=99},new(){Value=1},new(){Value=7}};return Find(in data,new Key<int>{Value=7})==2?7:0;", "interface IOrder<T>:IComparable<T>{}struct Key<T>:IOrder<Key<T>>{public int Value;public readonly int CompareTo(Key<T> other)=>Value<other.Value?-1:Value>other.Value?1:0;}", "static int Find<T>(in List<T> data,T value)where T:unmanaged,IComparable<T> =>data.BinarySearch(1,2,value,null);"), 1];
        yield return ["generic_comparer", Source("List<int> data=new(){99,9,7,3};return Find<int,Descending>(in data,7,default)==2?7:0;", Descending, "static int Find<T,C>(in List<T> data,T value,C comparer)where T:unmanaged where C:unmanaged,IComparer<T> =>data.BinarySearch(1,3,value,comparer);"), 1];
        yield return ["readonly_field_and_move", Source("Holder holder=new(){Data=new(){1,3,7}};ref readonly List<int> data=ref holder.Data;int found=data.BinarySearch(1,2,3,null);List<int> moved=holder.Data;return found==1&&moved.BinarySearch(1,2,5,null)==~2?7:0;", "struct Holder{public List<int> Data;}"), 1];
        yield return ["temporary", Source("return Make().BinarySearch(1,2,7,null)==2?7:0;", members:"static List<int> Make()=>new(){1,3,7};"), 1];
        yield return ["unit", Source("List<Unit> data=new(4){default,default,default};int found=data.BinarySearch(1,2,default(Unit),null);return found>=1&&found<3&&data.BinarySearch(3,0,default(Unit),null)==~3?7:0;", "struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}"), 0];
        yield return ["user_method", Source("Other other=default;return other.BinarySearch(1,2,3,4)==7?7:0;", "struct Other{public readonly int BinarySearch(int a,int b,int c,int d)=>7;}"), 0];
        yield return ["conversions", Source("List<int> data=new(){1,3,7};byte index=1,count=2;return data.BinarySearch(index,count,new Needle{Value=3},null)==1?7:0;", "struct Needle{public int Value;public static implicit operator int(Needle value)=>value.Value;}"), 1];
        yield return ["record", Source("List<Row> data=new(){new(99),new(1),new(3),new(7)};return data.BinarySearch(1,3,new Row(3),null)==2?7:0;", "readonly record struct Row(int Key):IComparable<Row>{public int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Absolute_results_and_resources_match_common_csharp(string name, string source, int allocations)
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
    [InlineData("new()", -1, 0)]
    [InlineData("new()", 1, 0)]
    [InlineData("new()", 0, -1)]
    [InlineData("new()", 0, 1)]
    [InlineData("new(){1,3,7}", -1, 0)]
    [InlineData("new(){1,3,7}", 4, 0)]
    [InlineData("new(){1,3,7}", 3, 1)]
    [InlineData("new(){1,3,7}", 1, 3)]
    [InlineData("new(){1,3,7}", 1, int.MaxValue)]
    [InlineData("new(){1,3,7}", int.MaxValue, int.MaxValue)]
    [InlineData("new(){1,3,7}", int.MinValue, int.MinValue)]
    public void Invalid_ranges_fail_before_comparing(string list, int index, int count)
    {
        var source = Source($"List<int> data={list};data.BinarySearch({index},{count},7,default(Failing));return 7;",
            "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("List.BinarySearch", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("List<int> data=new();return data.BinarySearch(0,0,7);", "SHP3015")]
    [InlineData("List<int> data=new();return data.BinarySearch(index:0,count:0,value:7,comparer:null);", "SHP3015")]
    [InlineData("List<int> data=new();return data.BinarySearch(0,count:0,item:7,index:0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.BinarySearch<int>(0,0,7,null);", "SHP3015")]
    [InlineData("List<int> data=new();int index=0;return data.BinarySearch(ref index,0,7,null);", "SHP3015")]
    [InlineData("List<int> data=new();int index;return data.BinarySearch(index,0,7,null);", "SHP2001")]
    [InlineData("List<int> data=new();int count;return data.BinarySearch(0,count,7,null);", "SHP2001")]
    [InlineData("List<int> data=new();int item;return data.BinarySearch(0,0,item,null);", "SHP2001")]
    [InlineData("List<int> data=new();Order comparer;return data.BinarySearch(0,0,7,comparer);", "SHP2001")]
    [InlineData("List<int> data;return data.BinarySearch(0,0,7,null);", "SHP2001")]
    [InlineData("List<int> data=new();return data.BinarySearch(0,0,7,new Other());", "SHP3015")]
    [InlineData("List<Other> data=new();return data.BinarySearch(0,0,default(Other),null);", "SHP3015")]
    [InlineData("List<int> data=new();return data.BinarySearch(0,0,7,new OwnerOrder());", "SHP3057")]
    public void Invalid_shapes_contracts_and_initialization_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "struct Order:IComparer<int>{public int State;public int Compare(int x,int y)=>State;}struct Other{public int Compare(int x,int y)=>0;}struct OwnerOrder:IComparer<int>{public int[] Buffer;public int Compare(int x,int y)=>0;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("data.BinarySearch(Replace(ref data),0,7,null)")]
    [InlineData("data.BinarySearch(0,Replace(ref data),7,null)")]
    [InlineData("data.BinarySearch(0,0,Replace(ref data),null)")]
    [InlineData("data.BinarySearch(0,0,7,NextOrder(ref data))")]
    [InlineData("data.BinarySearch(0,0,Consume(data),null)")]
    public void Source_is_borrowed_during_every_argument(string call)
    {
        var compilation = FrontendTests.Compile(Source("List<int> data=new();return " + call + ";", Descending,
            "static int Replace(ref List<int> data){data=new();return 0;}static int Consume(List<int> data)=>data.Count;static Descending NextOrder(ref List<int> data){data=new();return default;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    [Fact]
    public void Active_writable_view_prevents_even_an_empty_range_query()
    {
        var compilation = FrontendTests.Compile(Source("List<int> data=new(){7};Span<int> live=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data);int result=data.BinarySearch(0,0,7,null);live[0]=1;return result;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    private static readonly string Stateful = Source(
        "List<int> data=new(9){99,0,1,2,3,4,5,6,88};Order comparer=default;return data.BinarySearch(1,7,6,comparer)==7&&comparer.Calls==0?7:0;",
        "struct Order:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;int result=x<y?-1:x>y?1:0;if(Calls==2){int[] buffer=new int[1];buffer[0]=result;return buffer[0];}return result;}}");
    private static readonly string Snapshots = Source(
        "List<Row> data=new(5){new(){Key=99},new(){Key=1},new(){Key=3},new(){Key=7},new(){Key=-99}};Row needle=new(){Key=5};return data.BinarySearch(1,3,needle,null)==~3&&data[2].Key==3&&data[3].Key==7&&data[2].Calls==0&&needle.Key==5&&needle.Calls==0?7:0;",
        "struct Row:IComparable<Row>{public int Key,Calls;public int CompareTo(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero;}int[] buffer=new int[1];buffer[0]=Key<other.Key?-1:Key>other.Key?1:0;Key=999;other.Key=888;return buffer[0];}}");

    [Fact]
    public void Comparer_state_and_element_snapshots_keep_their_existing_contracts()
    {
        foreach (var (source, allocations) in new[] { (Stateful, 2), (Snapshots, 3) })
        {
            var compilation = FrontendTests.Compile(source);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(allocations, result.AllocationCount);
            Assert.Equal(allocations, result.DropCount);
            compilation.EmitLlvm();
        }
    }

    [Fact]
    public void All_argument_effects_precede_range_validation()
    {
        var source = Source("List<int> data=new();data.BinarySearch(-1,0,Crash(),null);return 7;", members:"static int Crash(){int zero=0;return 1/zero;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var error = Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.DoesNotContain("List.BinarySearch", error.Message);
        compilation.EmitLlvm();
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_range_combination_matches(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).Append(Stateful).Append(Snapshots).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" + string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index+1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "list-binary-range.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("List<int> data=new();data.BinarySearch(-1,0,7,null);")]
    [InlineData("List<int> data=new(){7};data.BinarySearch(0,1,7,default(Failing));")]
    [InlineData("List<Row> data=new(){default};data.BinarySearch(0,1,default(Row),null);")]
    public async Task Native_unused_results_preserve_range_and_callback_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;",
            "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}struct Row:IComparable<Row>{public int CompareTo(Row other){int zero=0;return 1/zero;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "range-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
