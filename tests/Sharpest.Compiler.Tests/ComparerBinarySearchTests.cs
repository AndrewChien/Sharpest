using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ComparerBinarySearchTests
{
    private const string Descending = "struct Descending:IComparer<int>{public readonly int Compare(int x,int y)=>x>y?int.MinValue:x<y?int.MaxValue:0;}";
    private static string Source(string body, string types = Descending, string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static readonly string StatefulSource = Source(
        "ReadOnlySpan<int> input=[0,1,2,3,4,5,6];Stateful c=default;return input.BinarySearch(6,c)==6&&c.Calls==0?7:0;",
        "struct Stateful:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;int result=x<y?-1:x>y?1:0;if(Calls==2){int[] buffer=new int[1];buffer[0]=result;return buffer[0];}return result;}}");

    public static IEnumerable<object[]> Values()
    {
        yield return ["descending", Source("Span<int> data=stackalloc int[]{9,7,3};ReadOnlySpan<int> read=data;Descending c=default;List<int> list=new(9){9,7,3};return data.BinarySearch(value:7,comparer:c)==1&&read.BinarySearch(8,c)==~1&&read.BinarySearch(10,c)==~0&&read.BinarySearch(0,c)==~3&&list.BinarySearch(item:3,comparer:c)==2&&list.BinarySearch(8,c)==~1&&read[1..].BinarySearch(3,c)==1?7:0;"), 1];
        yield return ["prefix", Source("List<int> list=new(9){9,7,3};list.RemoveAt(2);Descending c=default;int found=Read(in list,c);if(found!=1||list.BinarySearch(3,c)!=~2||list.Count!=2||list.Capacity!=9)return 1;list.Clear();if(list.BinarySearch(0,c)!=~0)return 2;List<int> moved=list;return moved.Count==0?7:0;", members:"static int Read(in List<int> list,Descending c)=>list.BinarySearch(7,c);"), 1];
        yield return ["generic", Source("ReadOnlySpan<int> input=[9,7,3];return Find<int,Descending>(input,7,default)==1?7:0;", members:"static int Find<T,C>(ReadOnlySpan<T> input,T value,C comparer)where T:unmanaged where C:unmanaged,IComparer<T> =>input.BinarySearch(value,comparer);"), 0];
        yield return ["inherited", Source("ReadOnlySpan<int> input=[1,3,7];return input.BinarySearch(3,new Ascending<int>())==1?7:0;", "interface IOrder<T>:IComparer<T>{}struct Ascending<T>:IOrder<int>{public readonly int Compare(int x,int y)=>x<y?-1:x>y?1:0;}"), 0];
        yield return ["argument_order", Source("int trace=0;int index=Input(ref trace).BinarySearch(comparer:Next(ref trace),value:Needle(ref trace));return index==1&&trace==132?7:0;", members:"static ReadOnlySpan<int> Input(ref int trace){trace=trace*10+1;return[9,7,3];}static int Needle(ref int trace){trace=trace*10+2;return 7;}static Descending Next(ref int trace){trace=trace*10+3;return default;}"), 0];
        yield return ["list_argument_order", Source("int trace=0;int index=Input(ref trace).BinarySearch(comparer:Next(ref trace),item:Needle(ref trace));return index==1&&trace==132?7:0;", members:"static List<int> Input(ref int trace){trace=trace*10+1;return new(){9,7,3};}static int Needle(ref int trace){trace=trace*10+2;return 7;}static Descending Next(ref int trace){trace=trace*10+3;return default;}"), 1];
        yield return ["empty_evaluation", Source("int trace=0;int result=ReadOnlySpan<int>.Empty.BinarySearch(Needle(ref trace),Next(ref trace));return result==~0&&trace==23?7:0;", "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}", "static int Needle(ref int trace){trace=trace*10+2;return 7;}static Failing Next(ref int trace){trace=trace*10+3;return default;}"), 0];
        yield return ["row", Source("Span<Row> input=stackalloc Row[]{new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=7,Tag=70}};Rows c=default;return input.BinarySearch(new Row{Key=3},c)==1&&input.BinarySearch(new Row{Key=5},c)==~2&&input[1].Tag==30?7:0;", "struct Row{public int Key,Tag;}struct Rows:IComparer<Row>{public readonly int Compare(Row x,Row y){int result=x.Key<y.Key?-1:x.Key>y.Key?1:0;x.Tag=0;y.Tag=0;return result;}}"), 0];
        yield return ["wide", Source("ReadOnlySpan<Wide> input=[new(){Key=1},new(){Key=3},new(){Key=7}];return input.BinarySearch(new Wide{Key=5},new WideOrder())==~2?7:0;", "struct Wide{public long Key,A,B,C,D,E;}struct WideOrder:IComparer<Wide>{public readonly int Compare(Wide x,Wide y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0;}"), 0];
        yield return ["nullable", Source("List<int?> input=new(5){null,1,3};NullableOrder c=default;return input.BinarySearch(null,c)==0&&input.BinarySearch(2,c)==~2?7:0;", "struct NullableOrder:IComparer<int?>{public readonly int Compare(int? x,int? y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0;}"), 1];
        yield return ["bool", Source("Span<bool> input=stackalloc bool[]{true,false};return input.BinarySearch(true,new BoolOrder())==0&&input.BinarySearch(false,new BoolOrder())==1?7:0;", "struct BoolOrder:IComparer<bool>{public readonly int Compare(bool x,bool y)=>x==y?0:x?-1:1;}"), 0];
        yield return ["tuple", Source("ReadOnlySpan<(int Key,int Tag)> input=[(1,10),(3,30)];return input.BinarySearch((3,0),new TupleOrder())==1?7:0;", "struct TupleOrder:IComparer<(int Key,int Tag)>{public readonly int Compare((int Key,int Tag) x,(int Key,int Tag) y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0;}"), 0];
        yield return ["enum", Source("ReadOnlySpan<Key> input=[Key.B,Key.A];return input.BinarySearch(Key.A,new KeyOrder())==1?7:0;", "enum Key:byte{A=0,B=255}struct KeyOrder:IComparer<Key>{public readonly int Compare(Key x,Key y)=>(byte)x>(byte)y?-1:x==y?0:1;}"), 0];
        yield return ["empty_struct", Source("ReadOnlySpan<Unit> input=[default,default];return input.BinarySearch(default,new UnitOrder())>=0?7:0;", "struct Unit{}struct UnitOrder:IComparer<Unit>{public readonly int Compare(Unit x,Unit y)=>0;}"), 0];
        yield return ["callback_allocates", Source("ReadOnlySpan<int> input=[1,3,7];return input.BinarySearch(3,new Allocating())==1?7:0;", "struct Allocating:IComparer<int>{public int Compare(int x,int y){int[] buffer=new int[1];buffer[0]=x;return buffer[0]<y?-1:buffer[0]>y?1:0;}}"), 1];
        yield return ["comparer_copy_before_needle", Source("ReadOnlySpan<int> input=[9,7,3];Direction c=new(){Descending=true};int index=input.BinarySearch(comparer:c,value:Needle(ref c));return index==1&&!c.Descending?7:0;", "struct Direction:IComparer<int>{public bool Descending;public readonly int Compare(int x,int y)=>x==y?0:(x>y)==Descending?-1:1;}", "static int Needle(ref Direction c){c.Descending=false;return 7;}"), 0];
        yield return ["needle_copy_before_comparer", Source("ReadOnlySpan<int> input=[9,7,3];int value=7;int index=input.BinarySearch(value,Next(ref value));return index==1&&value==100?7:0;", members:"static Descending Next(ref int value){value=100;return default;}"), 0];
        yield return ["floating_custom_order", Source("ReadOnlySpan<double> input=[double.PositiveInfinity,1,0,-0.0,double.NegativeInfinity,double.NaN];DoubleOrder c=default;int zero=input.BinarySearch(0.0,c);return input.BinarySearch(double.NaN,c)==5&&zero>=2&&zero<=3&&input.BinarySearch(2.0,c)==~1?7:0;", "struct DoubleOrder:IComparer<double>{public readonly int Compare(double x,double y)=>double.IsNaN(x)?double.IsNaN(y)?0:1:double.IsNaN(y)?-1:x>y?-1:x<y?1:0;}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Comparer_search_matches_common_csharp_semantics(string name, string source, int allocations)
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
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(1,0);", Descending, "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(comparable:1,comparer:new Descending());", Descending, "SHP3045")]
    [InlineData("List<int> data=new();return data.BinarySearch(value:1,comparer:new Descending());", Descending, "SHP3015")]
    [InlineData("ReadOnlySpan<int> data=[1];int item=1;return data.BinarySearch(ref item,new Descending());", Descending, "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(1,new Order());", "struct Order{public int Compare(int x,int y)=>0;}", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(1,new Order());", "struct Order:IComparer<long>{public int Compare(long x,long y)=>0;}", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(1,new Order());", "interface IComparer<T>{int Compare(T x,T y);}struct Order:IComparer<int>{public int Compare(int x,int y)=>0;}", "SHP3045")]
    [InlineData("ReadOnlySpan<int> data=[1];return data.BinarySearch(1,new Order());", "class Order:IComparer<int>{public int Compare(int x,int y)=>0;}", "SHP3057")]
    [InlineData("ReadOnlySpan<int> data=[1];Order c;return data.BinarySearch(1,c);", "struct Order:IComparer<int>{public int State;public int Compare(int x,int y)=>State;}", "SHP2001")]
    [InlineData("List<Owner> data=new();return data.BinarySearch(new Owner(),new Order());", "class Owner{}struct Order:IComparer<Owner>{public int Compare(Owner x,Owner y)=>0;}", "SHP3057")]
    public void Invalid_shapes_types_and_ownership_are_rejected(string body, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("data.BinarySearch(Change(ref data),new Descending())")]
    [InlineData("data.BinarySearch(1,Next(ref data))")]
    public void Argument_evaluation_cannot_replace_the_borrowed_source(string expression)
    {
        var source = Source("List<int> data=new(){1};return " + expression + ";", members:
            "static int Change(ref List<int> data){data=new();return 1;}static Descending Next(ref List<int> data){data=new();return default;}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    [Fact]
    public void Custom_helper_keeps_callback_effects_and_uses_static_dispatch()
    {
        var source = Source("ReadOnlySpan<int> input=[1,3,7];return input.BinarySearch(3,new Descending());");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var llvm = compilation.EmitLlvm();
        var header = llvm.Split('\n').Single(line => line.StartsWith("define internal i32 @sharpest_binary_search_comparer_", StringComparison.Ordinal));
        Assert.DoesNotContain("memory(", header);
        Assert.DoesNotContain("willreturn", header);
        Assert.Contains("%order = call i32 @s", llvm);
        Assert.DoesNotContain("@HeapAlloc", llvm);
    }

    [Fact]
    public void Mutable_state_is_retained_in_one_private_comparer_snapshot()
    {
        var compilation = FrontendTests.Compile(StatefulSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        compilation.EmitLlvm();
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_short_comparer_cases_match(bool optimize)
    {
        using var directory = new TestDirectory();
        // Each case has distinct nominal types; use namespaces to combine them into one native build.
        var cases = Values().Append(["private_state", StatefulSource, 1]).ToArray();
        var definitions = string.Concat(cases.Select((entry, index) => "namespace Case" + index + "{" +
            ((string)entry[1]).Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" +
            string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index + 1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "comparer-binary-search.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_unused_search_retains_state_and_callback_panic(bool optimize)
    {
        var source = Source("ReadOnlySpan<int> input=[0,1,2,3,4,5,6];input.BinarySearch(6,new Stateful());return 0;",
            "struct Stateful:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;if(Calls==2){int zero=0;return 1/zero;}return x<y?-1:x>y?1:0;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "comparer-binary-panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
