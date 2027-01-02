using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayFindAllTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=2,int reallocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations,reallocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("stable_order","int[] data={1,2,3,4,5};var selected=Array.FindAll(data,static x=>x%2==0);return selected.Length==2&&selected[0]==2&&selected[1]==4&&data[4]==5?7:0;");
        yield return Case("full_capacity_transfer","int[] data={1,2,3,4};var selected=Array.FindAll<int>(data,static x=>true);return selected.Length==4&&selected[3]==4?7:0;",reallocations:0);
        yield return Case("growing_result","int[] data=new int[33];for(int i=0;i<33;i++)data[i]=i;var selected=Array.FindAll(data,static x=>x%2==0);if(selected.Length!=17)return 1;for(int i=0;i<17;i++)if(selected[i]!=i*2)return 2;return 7;",reallocations:4);
        yield return Case("empty_factory","int[] data=Array.Empty<int>();int calls=0;var selected=Array.FindAll(data,Build(ref calls));return selected.Length==0&&calls==1?7:0;",0,0,"static Predicate<int> Build(ref int calls){calls++;return static x=>1/x>0;}");
        yield return Case("no_match","int[] data={1,3,5};var selected=Array.FindAll(data,static x=>false);return selected.Length==0&&data.Length==3?7:0;",1,0);
        yield return Case("callback_once","int[] data={1,2,3,4};var selected=Array.FindAll(data,Check);return selected.Length==2&&selected[0]==2&&selected[1]==4?7:0;",6,methods:"static bool Check(int x){Leaf probe=new(){Key=x};return probe.Key%2==0;}",types:"class Leaf{public int Key;}");
        yield return Case("copy_snapshot","Row[] data={new(){Key=7,A=11,B=13,C=17,D=19}};var selected=Array.FindAll(data,static x=>{x.Key=99;return true;});return selected[0].Key==7&&selected[0].D==19&&data[0].Key==7?7:0;",types:"struct Row{public long Key,A,B,C,D;}");
        yield return Case("record","Row[] data={new(1,false),new(7,true)};var selected=Array.FindAll(data,static x=>x.Active);return selected.Length==1&&selected[0].Key==7?7:0;",types:"readonly record struct Row(int Key,bool Active);");
        yield return Case("nullable_niche","bool?[] data={true,null,false,null};var selected=Array.FindAll(data,static x=>x is null);return selected.Length==2&&selected[0] is null&&selected[1] is null?7:0;");
        yield return Case("bool","bool[] data={false,true,false};var selected=Array.FindAll(data,static x=>x);return selected.Length==1&&selected[0]?7:0;");
        yield return Case("floating_bits","double[] data={-0.0,double.NaN,7.5};var selected=Array.FindAll(data,static x=>x==0.0||x>1.0);return selected.Length==2&&BitConverter.DoubleToInt64Bits(selected[0])==long.MinValue&&selected[1]==7.5?7:0;");
        yield return Case("tuple","(int key,bool active)[] data={(1,false),(7,true)};var selected=Array.FindAll(data,static x=>x.active);return selected.Length==1&&selected[0].key==7?7:0;");
        yield return Case("wide_enum","E[] data={E.A,E.B,E.A,E.B};var selected=Array.FindAll(data,static x=>x==E.B);return selected.Length==2&&selected[0]==E.B&&selected[1]==E.B?7:0;",types:"enum E:ulong{A=0,B=18446744073709551615UL}");
        yield return Case("delegate_without_default","Predicate<int> yes=static x=>true;Predicate<int> no=static x=>false;Predicate<int>[] data={yes,no,yes};var selected=Array.FindAll(data,static x=>x(7));return selected.Length==2&&selected[0](7)&&selected[1](7)?7:0;");
        yield return Case("nullable_delegate","Func<int>?[] data={static()=>7,null};var selected=Array.FindAll(data,static x=>x is not null);return selected.Length==1&&selected[0] is not null?7:0;");
        yield return Case("zero_size","Unit[] data=new Unit[5];var selected=Array.FindAll(data,static x=>true);return selected.Length==5?7:0;",0,0,types:"struct Unit{}");
        yield return Case("zero_size_callback_effects","Unit[] data=new Unit[3];var selected=Array.FindAll(data,Check);return selected.Length==3?7:0;",3,0,"static bool Check(Unit x){Leaf probe=new(){Key=7};return probe.Key==7;}","struct Unit{}class Leaf{public int Key;}");
        yield return Case("readonly_generic","short[] data={1,7};ref readonly short[] read=ref data;var selected=Select(in read,static x=>x==7);data[1]=3;return selected[0];",methods:"static T[] Select<T>(in T[] data,Predicate<T> match)where T:unmanaged=>Array.FindAll(data,match);");
        yield return Case("independent_move","int[] data={7,9};var selected=Array.FindAll(data,static x=>true);data[0]=1;selected[1]=3;int[] moved=data;return selected[0]==7&&moved[0]==1&&moved[1]==9?7:0;");
        yield return Case("replace_source","int[] data={1,7};data=Array.FindAll(data,static x=>x==7);return data.Length==1?data[0]:0;");
        yield return Case("temporary","var selected=Array.FindAll(Make(),static x=>x==7);return selected[0];",methods:"static int[] Make()=>new int[]{1,7};");
        yield return Case("ignored_result","int[] data={7};Array.FindAll(data,static x=>true);data[0]=3;return data[0]==3?7:0;");
        yield return Case("nested_filter","int[] data={1,3,7};var selected=Array.FindAll(Array.FindAll(data,static x=>x>1),static x=>x==7);return selected.Length==1?selected[0]:0;",3,2);
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static Predicate<int> Build(ref int trace){trace=trace*10+2;return static x=>x==7;}";
        yield return Case("source_first","int[] data={7};int trace=0;var selected=Array.FindAll(Once(ref data,ref trace),Build(ref trace));return trace==12?selected[0]:0;",methods:trace);
        yield return Case("source_last","int[] data={7};int trace=0;var selected=Array.FindAll(match:Build(ref trace),array:Once(ref data,ref trace));return trace==21?selected[0]:0;",methods:trace);
        yield return Case("before_source_mutation","int[] data={1};var selected=Array.FindAll(match:Build(ref data),array:data);return selected[0];",methods:"static Predicate<int> Build(ref int[] data){data[0]=7;return static x=>x==7;}");
        yield return Case("shared_factory","int[] data={7};var selected=Array.FindAll(data,Build(in data));return selected[0];",methods:"static Predicate<int> Build(in int[] data)=>data.Length==1?Yes:No;static bool Yes(int x)=>true;static bool No(int x)=>false;");
        yield return Case("alias","int[] data={7};var selected=A.FindAll(data,static x=>true);return selected[0];",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={7};var selected=FindAll(data,static x=>true);return selected[0];",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={1};return Array.FindAll(data,static x=>false);",1,0,types:"static class Array{public static int FindAll<T>(T[] data,Predicate<T> match)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Filtered_arrays_match_csharp_and_preserve_copy_resources(string name,string source,int allocations,int reallocations)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,$"{name}: {string.Join("\n",compilation.Diagnostics)}");
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.Equal(reallocations,result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Sparse_results_grow_by_matches_and_shrink_to_exact_length()
    {
        var compilation=FrontendTests.Compile(Source("int[] data=new int[1024];data[1023]=7;var selected=Array.FindAll(data,static x=>x==7);return selected.Length==1?selected[0]:0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(2,result.AllocationCount);
        Assert.Equal(2,result.DropCount);
        Assert.Equal(1,result.ReallocationCount);
        Assert.Equal(4096+16,result.TotalAllocatedPayloadBytes);
        Assert.Equal(4096+16,result.PeakLivePayloadBytes);
        Assert.Equal(4,result.TotalReallocatedPayloadBytes);
    }

    [Theory]
    [InlineData("Array.FindAll(data,Build(ref data));","static Predicate<int> Build(ref int[] data){data[0]=3;return static x=>true;}","","OWN2002")]
    [InlineData("Array.FindAll(data,Consume(data));","static Predicate<int> Consume(int[] data)=>static x=>true;","","OWN2002")]
    [InlineData("ref int first=ref data[0];Array.FindAll(data,static x=>true);first=3;","","","OWN2002")]
    [InlineData("int[] moved=data;Array.FindAll(data,static x=>true);","","","OWN2001")]
    [InlineData("Predicate<int> match;Array.FindAll(data,match);","","","SHP2001")]
    [InlineData("Leaf[] owned=Array.Empty<Leaf>();Array.FindAll(owned,static x=>true);","","class Leaf{public int Key;}","SHP3057")]
    [InlineData("","static T[] Bad<T>(T[] data,Predicate<T> match)=>Array.FindAll(data,match);","","SHP3057")]
    [InlineData("Func<int[],Predicate<int>,int[]> select=Array.FindAll<int>;","","","SHP3058")]
    public void Ownership_copy_and_method_group_contracts_are_checked(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;",methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("Array.FindAll(data,null);")]
    [InlineData("Func<int,bool> match=static x=>true;Array.FindAll(data,match);")]
    [InlineData("int limit=7;Array.FindAll(data,x=>x==limit);")]
    [InlineData("Array.FindAll(data,predicate:static x=>true);")]
    [InlineData("Array.FindAll(data,0,static x=>true);")]
    [InlineData("Array.FindAll(ref data,static x=>true);")]
    public void Invalid_predicates_captures_and_argument_shapes_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Fact]
    public void Forged_runtime_paths_do_not_grant_copy_proofs()
    {
        var source="namespace System{static class Array{public static T[] FindAll<T>(T[] array,Predicate<T> match)=>new T[]{array[0]};}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3014");
    }

    [Theory] [InlineData("0,int.MinValue","DivideByZeroException","除数为零")] [InlineData("int.MinValue,0","OverflowException","溢出")]
    public void Predicate_panics_follow_original_element_order(string values,string exception,string message)
    {
        var source=Source("int[] data={"+values+"};var selected=Array.FindAll(data,Match);return selected.Length;","static bool Match(int x){if(x==0)return 1/x>0;return checked(-x)>0;}");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception,((error as TargetInvocationException)?.InnerException??error).GetType().Name);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains(message,Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_order_growth_snapshots_and_ignored_full_scan(bool panic)
    {
        var source=panic
            ? Source("int[] data={7,0};Array.FindAll(data,static x=>x==7||1/x>0);return 7;")
            : Source("""
                int[] data=new int[33];for(int i=0;i<33;i++)data[i]=i;int trace=0;
                var selected=Array.FindAll(match:Build(ref trace),array:Once(ref data,ref trace));if(trace!=21||selected.Length!=17)return 1;
                for(int i=0;i<17;i++)if(selected[i]!=i*2)return 2;
                Row[] rows={new(){Key=7,A=11,B=13,C=17,D=19}};var copied=Array.FindAll(rows,static x=>{x.Key=99;return true;});
                if(copied[0].Key!=7||copied[0].D!=19||rows[0].Key!=7)return 3;
                Predicate<int>[] functions={static x=>true,static x=>false};var found=Array.FindAll(functions,static x=>x(7));if(found.Length!=1||!found[0](7))return 4;
                bool?[] flags={true,null,false,null};var missing=Array.FindAll(flags,static x=>x is null);if(missing.Length!=2||missing[0] is not null)return 5;
                double[] numbers={-0.0,double.NaN,7.5};var filtered=Array.FindAll(numbers,static x=>x==0.0||x>1.0);
                if(filtered.Length!=2||BitConverter.DoubleToInt64Bits(filtered[0])!=long.MinValue||filtered[1]!=7.5)return 10;
                Unit[] zero=new Unit[5];if(Array.FindAll(zero,static x=>true).Length!=5)return 6;
                int[] none=Array.Empty<int>();if(Array.FindAll(none,static x=>1/x>0).Length!=0)return 8;
                data[32]=99;return selected[16]==32?7:9;
                ""","static Predicate<int> Build(ref int trace){trace=trace*10+2;return static x=>x%2==0;}static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}",
                "struct Row{public long Key,A,B,C,D;}struct Unit{}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        if(!panic)Assert.Equal(7,compilation.InterpretWithResources().ExitCode);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"array-find-all.exe"),optimize:true);
        Assert.Equal(panic?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
