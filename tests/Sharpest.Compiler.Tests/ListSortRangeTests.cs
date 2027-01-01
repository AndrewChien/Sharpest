using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListSortRangeTests
{
    private const string Descending = "struct Descending:IComparer<int>{public readonly int Compare(int x,int y)=>x>y?int.MinValue:x<y?int.MaxValue:0;}";
    private static string Source(string body, string types = "", string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, low, middle, high) in new[] {
            ("byte", "0", "128", "byte.MaxValue"), ("sbyte", "sbyte.MinValue", "0", "sbyte.MaxValue"),
            ("short", "short.MinValue", "0", "short.MaxValue"), ("ushort", "0", "32768", "ushort.MaxValue"),
            ("char", "'\\0'", "'\\ud800'", "'\\uffff'"),
            ("int", "int.MinValue", "0", "int.MaxValue"), ("uint", "0", "2147483648u", "uint.MaxValue"),
            ("long", "long.MinValue", "0", "long.MaxValue"), ("ulong", "0", "9223372036854775808ul", "ulong.MaxValue"),
            ("nint", "nint.MinValue", "0", "nint.MaxValue"), ("nuint", "0", "(nuint)9223372036854775808ul", "nuint.MaxValue"),
            ("float", "float.NegativeInfinity", "-0.0f", "float.PositiveInfinity"),
            ("double", "double.NegativeInfinity", "-0.0", "double.PositiveInfinity") })
            yield return [type, Source($$"""
                List<{{type}}> data=new(9){ {{high}},{{high}},{{middle}},{{low}},{{low}} };
                data.Sort(1,3,null);
                if(data[0]!={{high}}||data[1]!={{low}}||data[2]!={{middle}}||data[3]!={{high}}||data[4]!={{low}})return 1;
                data.Sort(index:2,count:0,comparer:default);data.Sort(data.Count,0,null);
                return data.Count==5&&data.Capacity==9&&data.BinarySearch(1,3,{{middle}},null)==2?7:0;
                """), 1];
        yield return ["bool", Source("List<bool> data=new(5){true,true,false,true,false};data.Sort(1,3,null);return data[0]&&!data[1]&&data[2]&&data[3]&&!data[4]?7:0;"), 1];
        yield return ["boundaries", Source("ReadOnlySpan<int> lengths=[0,1,2,7,15,16,17,33];for(int sample=0;sample<lengths.Length;sample++){int length=lengths[sample];List<int> data=new(36);for(int i=0;i<36;i++)data.Add(1000+i);for(int i=0;i<length;i++)data[i+1]=length-i;data.Sort(1,length,null);if(data[0]!=1000)return 1;for(int i=0;i<length;i++)if(data[i+1]!=i+1)return 2;for(int i=length+1;i<36;i++)if(data[i]!=1000+i)return 3;}return 7;"), 8];
        yield return ["nan_and_zero_bits", Source("List<double> data=new(7){99,0.0,double.NaN,double.PositiveInfinity,-0.0,double.NegativeInfinity,-99};data.Sort(1,5,null);if(data[0]!=99||data[6]!=-99||!double.IsNaN(data[1])||data[2]!=double.NegativeInfinity||data[5]!=double.PositiveInfinity||data[3]!=0.0||data[4]!=0.0)return 1;return BitConverter.DoubleToInt64Bits(data[3])!=BitConverter.DoubleToInt64Bits(data[4])?7:0;"), 1];
        yield return ["descending", Source("List<int> data=new(5){99,1,7,3,-99};Descending c=default;data.Sort(1,3,c);return data[0]==99&&data[1]==7&&data[2]==3&&data[3]==1&&data[4]==-99&&data.BinarySearch(1,3,3,c)==2?7:0;", Descending), 1];
        yield return ["named_order", Source("List<int> data=new(){99,1,7,3};int trace=0;Once(ref data,ref trace).Sort(comparer:NextOrder(ref trace),count:Next(ref trace,3,3),index:Next(ref trace,4,1));return trace==1234&&data[0]==99&&data[1]==7&&data[3]==1?7:0;", Descending, "static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static Descending NextOrder(ref int trace){trace=trace*10+2;return default;}static int Next(ref int trace,int code,int value){trace=trace*10+code;return value;}"), 1];
        yield return ["argument_snapshots", Source("List<int> data=new(){99,7,3,-99};int index=1;data.Sort(index,Next(ref index),null);return index==0&&data[0]==99&&data[1]==3&&data[2]==7&&data[3]==-99?7:0;", members:"static int Next(ref int index){index=0;return 2;}"), 1];
        yield return ["shared_reads_during_arguments", Source("List<int> data=new(){99,1,7,3};data.Sort(Start(in data),data.Count-1,NextOrder(in data));return data[0]==99&&data[1]==7&&data[3]==1?7:0;", Descending, "static int Start(in List<int> data)=>data.Count-3;static Descending NextOrder(in List<int> data)=>default;"), 1];
        yield return ["empty_and_single", Source("List<int> empty=new();List<int> single=new(){7};int calls=0;empty.Sort(0,0,Next(ref calls));single.Sort(0,1,Next(ref calls));single.Sort(1,0,Next(ref calls));return calls==3&&single[0]==7?7:0;", "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}", "static Failing Next(ref int calls){calls++;return default;}"), 1];
        yield return ["effective_prefix", Source("List<int> data=new(9){7,1,3,99};data.RemoveAt(3);data.Sort(0,data.Count,null);if(data[0]!=1||data[2]!=7||data.Count!=3||data.Capacity!=9)return 1;data.Clear();data.Sort(0,0,(default));return data.Count==0&&data.Capacity==9?7:0;"), 1];
        yield return ["generic_comparer", Source("List<int> data=new(){99,1,7,3};Order<int,Descending>(ref data,default);return data[0]==99&&data[1]==7&&data[3]==1?7:0;", Descending, "static void Order<T,C>(ref List<T> data,C comparer)where T:unmanaged where C:unmanaged,IComparer<T>{data.Sort(1,3,comparer);}"), 1];
        yield return ["generic_default", Source("List<int> data=new(){99,7,1,3};Order(ref data);return data[0]==99&&data[1]==1&&data[3]==7?7:0;", members:"static void Order<T>(ref List<T> data)where T:unmanaged{data.Sort(1,3,null);}"), 1];
        yield return ["wide_comparable", Source("List<Row> data=new(5){new(){Key=99},new(){Key=7,Tag=77},new(){Key=1,Tag=11},new(){Key=3,Tag=33},new(){Key=-99}};data.Sort(1,3,null);return data[0].Key==99&&data[1].Tag==11&&data[2].Tag==33&&data[3].Tag==77&&data[4].Key==-99?7:0;", "struct Row:IComparable<Row>{public long Key,Tag,A,B,C,D;public readonly int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"), 1];
        yield return ["record", Source("List<Row> data=new(){new(99),new(7),new(1),new(3)};data.Sort(1,3,null);return data[0].Key==99&&data[1].Key==1&&data[3].Key==7?7:0;", "readonly record struct Row(int Key):IComparable<Row>{public int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"), 1];
        yield return ["generic_inherited_comparable", Source("List<Row<int>> data=new(){new(){Key=99},new(){Key=7},new(){Key=1},new(){Key=3}};Order(ref data);return data[0].Key==99&&data[1].Key==1&&data[3].Key==7?7:0;", "interface IOrder<T>:IComparable<T>{}struct Row<T>:IOrder<Row<T>>{public int Key;public readonly int CompareTo(Row<T> other)=>Key<other.Key?-1:Key>other.Key?1:0;}", "static void Order<T>(ref List<T> data)where T:unmanaged,IComparable<T>{data.Sort(1,3,null);}"), 1];
        yield return ["nullable_comparer", Source("List<int?> data=new(){99,7,null,3};data.Sort(1,3,default(Order));return data[0].Value==99&&!data[1].HasValue&&data[2].Value==3&&data[3].Value==7?7:0;", "struct Order:IComparer<int?>{public readonly int Compare(int? x,int? y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0;}"), 1];
        yield return ["field_and_move", Source("Holder holder=new(){Data=new(){99,7,1,3}};holder.Data.Sort(1,3,null);List<int> moved=holder.Data;return moved[0]==99&&moved[1]==1&&moved[3]==7?7:0;", "struct Holder{public List<int> Data;}"), 1];
        yield return ["temporary_and_conversion", Source("int trace=0;Make(ref trace).Sort(Next(ref trace),2,null);List<int> data=new(){99,7,3};byte index=1,count=2;data.Sort(index,count,null);return trace==12&&data[0]==99&&data[1]==3&&data[2]==7?7:0;", members:"static List<int> Make(ref int trace){trace=trace*10+1;return new(){99,7,3};}static int Next(ref int trace){trace=trace*10+2;return 1;}"), 2];
        yield return ["conditional_comparer", Source("List<int> data=new(){99,1,7,3};bool reverse=true;data.Sort(1,3,reverse?new Descending():default);data.Sort(1,3,reverse switch{true=>new Descending(),_=>default});return data[0]==99&&data[1]==7&&data[3]==1?7:0;", Descending), 1];
        yield return ["unit", Source("List<Unit> data=new(4){default,default,default};data.Sort(1,2,null);return data.Count==3?7:0;", "struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}"), 0];
        yield return ["user_method", Source("Other data=default;data.Sort(1,2,3);return data.Value==7?7:0;", "struct Other{public int Value;public void Sort(int index,int count,int comparer){Value=7;}}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Window_results_match_common_csharp_without_sort_allocations(string name, string source, int allocations)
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
    public void Invalid_ranges_panic_before_calling_the_comparer(string list, int index, int count)
    {
        var source = Source($"List<int> data={list};data.Sort({index},{count},default(Failing));return 7;",
            "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("List.Sort", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("List<int> data=new();data.Sort(0,0);", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(index:0,count:0,comparison:null);", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(0,count:0,index:0);", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort<int>(0,0,null);", "SHP3015")]
    [InlineData("List<int> data=new();int index=0;data.Sort(ref index,0,null);", "SHP3015")]
    [InlineData("List<int> data=new();int index;data.Sort(index,0,null);", "SHP2001")]
    [InlineData("List<int> data=new();int count;data.Sort(0,count,null);", "SHP2001")]
    [InlineData("List<int> data;data.Sort(0,0,null);", "SHP2001")]
    [InlineData("List<int> data=new();Uninitialized comparer;data.Sort(0,0,comparer);", "SHP2001")]
    [InlineData("List<int> data=new();data.Sort(0,0,new Other());", "SHP3015")]
    [InlineData("List<Other> data=new();data.Sort(0,0,null);", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(0,0,new OwnerOrder());", "SHP3057")]
    [InlineData("List<Owner> data=new();data.Sort(0,0,null);", "SHP3057")]
    [InlineData("List<int> data=new();Read(in data);", "SHP3006")]
    public void Invalid_shapes_types_ownership_and_initialization_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 7;", Descending + "struct Uninitialized:IComparer<int>{public int State;public int Compare(int x,int y)=>State;}struct Other{public int Compare(int x,int y)=>0;}struct OwnerOrder:IComparer<int>{public int[] Buffer;public int Compare(int x,int y)=>0;}class Owner{}",
            body.Contains("Read(in data)", StringComparison.Ordinal) ? "static void Read(in List<int> data){data.Sort(0,0,null);}" : ""));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("data.Sort(Replace(ref data),0,null);")]
    [InlineData("data.Sort(0,Replace(ref data),null);")]
    [InlineData("data.Sort(0,0,NextOrder(ref data));")]
    [InlineData("data.Sort(Consume(data),0,null);")]
    [InlineData("ReadOnlySpan<int> live=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data);data.Sort(0,0,null);return live[0];")]
    [InlineData("ref int live=ref data[0];data.Sort(0,0,null);return live;")]
    public void Source_mutation_moves_and_live_borrows_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> data=new(){7};" + body + "return 7;", Descending,
            "static int Replace(ref List<int> data){data=new();return 0;}static int Consume(List<int> data)=>data.Count;static Descending NextOrder(ref List<int> data){data=new();return default;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    private static readonly string Stateful = Source(
        "List<int> data=new(){99,3,1,2};Counter c=default;data.Sort(1,3,c);return c.Calls==0&&data[0]==99&&data[1]==1&&data[2]==2&&data[3]==3?7:0;",
        "struct Counter:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;if(Calls==1&&x==2){int zero=0;return 1/zero;}int result=x<y?-1:x>y?1:0;if(Calls==2){int[] buffer=new int[1];buffer[0]=result;return buffer[0];}return result;}}");
    private static readonly string Snapshots = Source(
        "List<Row> data=new(){new(){Key=99},new(){Key=3,Tag=33},new(){Key=1,Tag=11},new(){Key=-99}};data.Sort(1,2,null);return data[0].Key==99&&data[1].Key==1&&data[1].Tag==11&&data[2].Key==3&&data[2].Tag==33&&data[1].Calls==0&&data[2].Calls==0&&data[3].Key==-99?7:0;",
        "struct Row:IComparable<Row>{public int Key,Tag,Calls;public int CompareTo(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero;}int[] buffer=new int[1];buffer[0]=Key<other.Key?-1:Key>other.Key?1:0;Key=999;other.Key=888;return buffer[0];}}");

    [Fact]
    public void Private_comparer_state_and_complete_element_snapshots_preserve_effects()
    {
        foreach (var source in new[] { Stateful, Snapshots })
        {
            var compilation = FrontendTests.Compile(source);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(2, result.AllocationCount);
            Assert.Equal(2, result.DropCount);
            compilation.EmitLlvm();
        }
    }

    [Fact]
    public void Argument_panic_precedes_invalid_range_validation()
    {
        var compilation = FrontendTests.Compile(Source("List<int> data=new();data.Sort(-1,Crash(),null);return 7;", members:"static int Crash(){int zero=0;return 1/zero;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.DoesNotContain("List.Sort", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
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
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "list-sort-range.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("List<int> data=new();data.Sort(-1,0,null);")]
    [InlineData("List<int> data=new(){7,1};data.Sort(0,2,default(Failing));")]
    [InlineData("List<Row> data=new(){default,default};data.Sort(0,2,null);")]
    public async Task Native_unused_output_keeps_range_and_callback_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;",
            "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}struct Row:IComparable<Row>{public int CompareTo(Row other){int zero=0;return 1/zero;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sort-range-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
