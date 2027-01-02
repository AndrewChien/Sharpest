using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayPredicateQueryTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("all_overloads","""
            int[] data={1,7,3,7};
            return Array.Exists(data,static x=>x==7)&&Array.TrueForAll(data,static x=>x>0)&&
                Array.Find(data,static x=>x>1)==7&&Array.FindLast(data,static x=>x<7)==3&&
                Array.FindIndex(data,static x=>x==7)==1&&Array.FindIndex(data,2,static x=>x==7)==3&&
                Array.FindIndex(data,2,1,static x=>x==7)==-1&&Array.FindLastIndex(data,static x=>x==7)==3&&
                Array.FindLastIndex(data,2,static x=>x==7)==1&&Array.FindLastIndex(data,2,1,static x=>x==7)==-1&&data.Length==4?7:0;
            """);
        yield return Case("empty","""
            int[] data=Array.Empty<int>();int calls=0;
            return !Array.Exists(data,Build(ref calls))&&Array.TrueForAll(data,Build(ref calls))&&
                Array.Find(data,Build(ref calls))==0&&Array.FindLast(data,Build(ref calls))==0&&
                Array.FindIndex(data,0,0,Build(ref calls))==-1&&Array.FindLastIndex(data,-1,0,Build(ref calls))==-1&&calls==6?7:0;
            """,0,"static Predicate<int> Build(ref int calls){calls++;return static x=>1/x>0;}");
        yield return Case("zero_windows","int[] data={0,7,0};return Array.FindIndex(data,3,static x=>1/x>0)==-1&&Array.FindIndex(data,3,0,static x=>1/x>0)==-1&&Array.FindLastIndex(data,0,0,static x=>1/x>0)==-1?7:0;");
        yield return Case("short_circuit","""
            int[] data={7,0};int[] reverse={0,7};return Array.Exists(data,static x=>x==7||1/x>0)&&
                !Array.TrueForAll(data,static x=>x!=7&&1/x>0)&&Array.Find(data,static x=>x==7||1/x>0)==7&&
                Array.FindLast(reverse,static x=>x==7||1/x>0)==7&&Array.FindLastIndex(reverse,static x=>x==7||1/x>0)==1?7:0;
            """,2);
        yield return Case("callback_count","int[] data={1,3,2,0};return Array.FindIndex(data,Check)==2?7:0;",4,
            "static bool Check(int x){Leaf probe=new(){Value=x};return probe.Value%2==0;}","class Leaf{public int Value;}");
        yield return Case("value_snapshot","Row[] data={new(){Key=7,A=11,B=13,C=17,D=19}};Row result=Array.FindLast(data,static x=>{x.Key=99;return true;});return result.Key==7&&result.D==19&&data[0].Key==7&&Array.Find(data,static x=>false).A==0?7:0;",
            types:"struct Row{public long Key,A,B,C,D;}");
        yield return Case("record","Row[] data={new(1,true),new(7,false)};Row item=Array.Find(data,static x=>x.Key==7);return item.Key==7&&!item.Active&&Array.FindLastIndex(data,static x=>x.Active)==0?7:0;",types:"readonly record struct Row(int Key,bool Active);");
        yield return Case("nullable_niche","bool?[] data={true,false};return Array.Find(data,static x=>!x.HasValue) is null&&Array.FindLast(data,static x=>x==false)==false?7:0;");
        yield return Case("enum","E[] data={E.A,E.B};return Array.FindLast(data,static x=>x==E.B)==E.B&&Array.FindIndex(data,static x=>x==E.B)==1?7:0;",types:"enum E:ulong{A=0,B=18446744073709551615UL}");
        yield return Case("zero_size","Unit[] data=new Unit[3];return Array.Exists(data,static x=>true)&&Array.FindLastIndex(data,static x=>true)==2&&Array.Find(data,static x=>false)==default(Unit)?7:0;",0,types:"readonly record struct Unit;");
        yield return Case("nonnull_delegate","Func<int>[] data={static()=>1,static()=>7};return Array.Exists(data,static x=>x()==7)&&Array.FindLastIndex(data,static x=>x()==7)==1?7:0;");
        yield return Case("nullable_delegate","Func<int>?[] data={static()=>7,null};Func<int>? found=Array.FindLast(data,static x=>x is not null);Func<int> read=found??Fallback;return Array.Find(data,static x=>false) is null&&found is not null&&read()==7?7:0;",methods:"static int Fallback()=>0;");
        yield return Case("default_without_constructor","Row[] data={new Row()};return Array.Find(data,static x=>false).Key==0&&Array.FindLast(data,static x=>false).Key==0?7:0;",types:"struct Row{public int Key;public Row(){Key=7;}}");
        yield return Case("readonly_and_generic","int[] data={1,7};ref readonly int[] read=ref data;return Read(in read)&&Locate(in data,static x=>x==7)==1&&Array.Find<int>(read,static x=>x==7)==7?7:0;",methods:
            "static bool Read(in int[] data)=>Array.Exists(data,static x=>x==7);static int Locate<T>(in T[] data,Predicate<T> match)where T:unmanaged=>Array.FindLastIndex(data,match);");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}static Predicate<int> Build(ref int trace){trace=trace*10+4;return static x=>x==7;}";
        yield return Case("array_middle","int[] data={1,7,7};int trace=0;int result=Array.FindIndex(startIndex:Arg(ref trace,1,1),array:Once(ref data,ref trace),count:Arg(ref trace,3,2),match:Build(ref trace));return trace==1234&&result==1?7:0;",methods:trace);
        yield return Case("array_last","int[] data={1,7,7};int trace=0;int result=Array.FindLastIndex(match:Build(ref trace),count:Arg(ref trace,3,2),startIndex:Arg(ref trace,1,2),array:Once(ref data,ref trace));return trace==4312&&result==2?7:0;",methods:trace);
        yield return Case("before_source_mutation","int[] data={1};return Array.FindIndex(match:Build(ref data),array:data)==0?7:0;",methods:"static Predicate<int> Build(ref int[] data){data[0]=7;return static x=>x==7;}");
        yield return Case("argument_snapshot","int[] data={0,7};int start=1;return Array.FindIndex(data,start,Reset(ref start))==1&&start==0?7:0;",methods:"static Predicate<int> Reset(ref int start){start=0;return static x=>x==7;}");
        yield return Case("shared_argument","int[] data={7};return Array.Exists(data,Build(in data))?7:0;",methods:"static Predicate<int> Build(in int[] data)=>data.Length==1?Yes:No;static bool Yes(int x)=>true;static bool No(int x)=>false;");
        yield return Case("temporary","return Array.FindLast(Make(),static x=>x>1)==7?7:0;",methods:"static int[] Make()=>new int[]{1,7};");
        yield return Case("move_after_query","int[] data={7};bool found=Array.Exists(data,static x=>x==7);data[0]=3;int[] moved=data;return found&&moved[0]==3?7:0;");
        yield return Case("alias","int[] data={7};return A.Exists(data,static x=>x==7)?7:0;",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={7};return FindLastIndex(data,static x=>x==7)==0?7:0;",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={7};return Array.Exists(data,static x=>false)?7:0;",types:"static class Array{public static bool Exists<T>(T[] data,Predicate<T> match)=>true;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Queries_match_csharp_and_preserve_source_resources(string name,string source,int allocations)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,$"{name}: {string.Join("\n",compilation.Diagnostics)}");
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int[] data={7};Array.Exists(data,Build(ref data));","static Predicate<int> Build(ref int[] data){data[0]=3;return static x=>true;}","","OWN2002")]
    [InlineData("int[] data={7};Array.Exists(data,Consume(data));","static Predicate<int> Consume(int[] data)=>static x=>true;","","OWN2002")]
    [InlineData("int[] data={7};ref int first=ref data[0];Array.Exists(data,static x=>true);first=3;","","","OWN2002")]
    [InlineData("int[] data={7};int[] moved=data;Array.Find(data,static x=>true);","","","OWN2001")]
    [InlineData("Leaf[] data=Array.Empty<Leaf>();Array.Exists(data,static x=>true);","","class Leaf{public int Key;}","SHP3057")]
    [InlineData("","static int Bad<T>(T[] data,Predicate<T> match)=>Array.FindIndex(data,match);","","SHP3057")]
    [InlineData("Func<int>[] data={static()=>7};Array.Find(data,static x=>true);","","","SHP3005")]
    [InlineData("Row[] data=Array.Empty<Row>();Array.FindLast(data,static x=>true);","","struct Row{public Func<int> Read;}","SHP3005")]
    [InlineData("Func<int[],Predicate<int>,bool> exists=Array.Exists<int>;","","","SHP3058")]
    public void Ownership_copy_default_and_method_group_boundaries_are_checked(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 0;",methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("Array.Exists(data,null);")]
    [InlineData("Func<int,bool> match=static x=>true;Array.Exists(data,match);")]
    [InlineData("int limit=7;Array.Exists(data,x=>x==limit);")]
    [InlineData("Array.FindIndex(data,count:1,match:static x=>true);")]
    [InlineData("Array.Exists(ref data,static x=>true);")]
    public void Invalid_predicates_and_argument_shapes_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Theory]
    [InlineData("Array.FindIndex(data,-1,0,static x=>1/x>0)",3)]
    [InlineData("Array.FindIndex(data,3,1,static x=>1/x>0)",3)]
    [InlineData("Array.FindIndex(data,1,int.MaxValue,static x=>1/x>0)",3)]
    [InlineData("Array.FindLastIndex(data,0,0,static x=>1/x>0)",0)]
    [InlineData("Array.FindLastIndex(data,-1,1,static x=>1/x>0)",0)]
    [InlineData("Array.FindLastIndex(data,3,0,static x=>1/x>0)",3)]
    [InlineData("Array.FindLastIndex(data,1,3,static x=>1/x>0)",3)]
    [InlineData("Array.FindLastIndex(data,1,-1,static x=>1/x>0)",3)]
    public void Invalid_ranges_are_checked_before_callbacks(string call,int size)
    {
        var source=Source($"int[] data=new int[{size}];return {call};");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>((error as TargetInvocationException)?.InnerException??error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Predicate_factory_executes_before_range_validation()
    {
        var source=Source("int[] data=Array.Empty<int>();return Array.FindLastIndex(data,0,Build());","static Predicate<int> Build(){int zero=0;int fail=1/zero;return static x=>true;}");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((error as TargetInvocationException)?.InnerException??error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Fact]
    public void Forged_runtime_paths_do_not_grant_copy_capabilities()
    {
        var source="namespace System{static class Array{public static bool Exists<T>(T[] array,Predicate<T> match)=>match(array[0]);}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3014");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_and_empty_reverse_range(bool invalid)
    {
        var source=invalid
            ? Source("Unit[] data=new Unit[0];Array.FindLastIndex(data,0,0,static x=>true);return 7;",types:"struct Unit{}")
            : Source("""
                int[] data={0,1,7,3,7};int trace=0;
                if(Array.FindLastIndex(match:Build(ref trace),array:Once(ref data,ref trace),startIndex:3,count:3)!=2||trace!=12)return 1;
                if(!Array.Exists(data,static x=>x==7)||Array.TrueForAll(data,static x=>x!=0)||Array.Find(data,static x=>x>1)!=7||Array.FindLast(data,static x=>x<7)!=3)return 2;
                if(Array.FindIndex(data,2,2,static x=>x==7)!=2||Array.FindLastIndex(data,static x=>x==7)!=4)return 3;
                Row[] rows={new(){Key=7,A=11,B=13,C=17,D=19}};Row found=Array.FindLast(rows,static x=>{x.Key=99;return true;});
                if(found.Key!=7||found.D!=19||rows[0].Key!=7||Array.Find(rows,static x=>false).A!=0)return 4;
                bool?[] flags={true,false};if(Array.Find(flags,static x=>false) is not null)return 5;
                Func<int>?[] functions={static()=>7,null};Func<int>? foundFunction=Array.FindLast(functions,static x=>x is not null);
                Func<int> read=foundFunction??Fallback;if(foundFunction is null||read()!=7||Array.Find(functions,static x=>false) is not null)return 6;
                Unit[] zero=new Unit[3];if(Array.FindLastIndex(zero,static x=>true)!=2)return 8;
                int[] empty=Array.Empty<int>();return Array.FindLastIndex(empty,-1,0,static x=>1/x>0)==-1&&Array.FindLast(empty,static x=>true)==0?7:9;
                ""","static int Fallback()=>0;static Predicate<int> Build(ref int trace){trace=trace*10+1;return static x=>x==7;}static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}",
                "struct Row{public long Key,A,B,C,D;}struct Unit{}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        if(!invalid)Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"predicate.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
