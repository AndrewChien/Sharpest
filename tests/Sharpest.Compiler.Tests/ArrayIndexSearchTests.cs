using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayIndexSearchTests
{
    private const string Row="struct Row:IEquatable<Row>{public int Key,Tag;public long A,B,C,D;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach(var type in new[]{"byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"})
            yield return Case(type,$$"""
                {{type}}[] data={({{type}})7,({{type}})1,({{type}})7,({{type}})3,({{type}})7};
                if(Array.IndexOf(data,({{type}})7)!=0||Array.IndexOf<{{type}}>(data,({{type}})7,1)!=2||Array.IndexOf(data,({{type}})7,1,1)!=-1)return 1;
                if(Array.LastIndexOf(data,({{type}})7)!=4||Array.LastIndexOf<{{type}}>(data,({{type}})7,3)!=2||Array.LastIndexOf(data,({{type}})7,3,1)!=-1)return 2;
                return Array.IndexOf(data,({{type}})7,5,0)==-1&&Array.LastIndexOf(data,({{type}})7,0,0)==-1&&data[2]==({{type}})7?7:0;
                """);
        yield return Case("bool","bool[] data={false,true,false};return Array.IndexOf(data,false)==0&&Array.LastIndexOf(data,false)==2&&Array.IndexOf(data,true,1,1)==1?7:0;");
        yield return Case("nan_zero","double[] data={double.NaN,-0.0,double.NaN,0.0};return Array.IndexOf(data,double.NaN)==0&&Array.LastIndexOf(data,-double.NaN)==2&&Array.IndexOf(data,0.0)==1&&Array.LastIndexOf(data,-0.0)==3?7:0;");
        yield return Case("enum_signed","E[] data={E.High,E.Low,E.High};return Array.IndexOf(data,E.Low)==1&&Array.LastIndexOf(data,(E)(-7),2,2)==1&&Array.LastIndexOf(data,E.High)==2?7:0;",types:"enum E:sbyte{Low=-7,High=7}");
        yield return Case("enum_unsigned","E[] data={E.High,E.Low,E.High};return Array.IndexOf(data,E.High,1)==2&&Array.LastIndexOf(data,E.High,1)==0?7:0;",types:"enum E:ulong{Low=0,High=ulong.MaxValue}");
        yield return Case("empty","int[] data=Array.Empty<int>();return Array.IndexOf(data,7)==-1&&Array.IndexOf(data,7,0)==-1&&Array.IndexOf(data,7,0,0)==-1&&Array.LastIndexOf(data,7)==-1&&Array.LastIndexOf(data,7,-1)==-1&&Array.LastIndexOf(data,7,0)==-1&&Array.LastIndexOf(data,7,-1,0)==-1&&Array.LastIndexOf(data,7,0,0)==-1?7:0;",0);
        yield return Case("row","Row[] data={new(){Key=7,Tag=10},new(){Key=1,Tag=20},new(){Key=7,Tag=30}};return Array.IndexOf(data,new Row{Key=7,Tag=99})==0&&Array.LastIndexOf(data,new Row{Key=7,Tag=99})==2&&data[2].Tag==30?7:0;",types:Row);
        yield return Case("record","Row[] data={new(7),new(1),new(7)};return Array.IndexOf(data,new Row(7),1)==2&&Array.LastIndexOf(data,new Row(7),1)==0?7:0;",types:"readonly record struct Row(int Key):IEquatable<Row>;");
        yield return Case("generic","int[] data={7,1,7};return Find(in data,7)==2?7:0;",methods:"static int Find<T>(in T[] data,T value)where T:unmanaged=>Array.LastIndexOf(data,value);");
        yield return Case("generic_equatable","Row[] data={new(){Key=7},new(){Key=1},new(){Key=7}};return Find(in data,new Row{Key=7})==2?7:0;",methods:"static int Find<T>(in T[] data,T value)where T:unmanaged,IEquatable<T> =>Array.LastIndexOf(data,value);",types:Row);
        yield return Case("readonly_and_move","int[] data={7,1,7};ref readonly int[] read=ref data;int found=Find(in read);data[0]=3;int[] moved=data;return found==2&&moved[0]==3?7:0;",methods:"static int Find(in int[] data)=>Array.LastIndexOf(data,7);");
        yield return Case("shared_view","int[] data={7,1,7};ReadOnlySpan<int> read=data;int found=Array.LastIndexOf(data,read[0]);return found==2&&read[2]==7?7:0;");
        yield return Case("temporary","return Array.LastIndexOf(new int[]{7,1,7},7)==2?7:0;");
        yield return Case("field","Holder holder=new(){Data=new int[]{7,1,7}};int found=Array.IndexOf(holder.Data,7);return found==0&&holder.Data[2]==7?7:0;",types:"struct Holder{public int[] Data;}");
        yield return Case("jagged","int[][] data={new int[]{7,1,7}};int found=Array.LastIndexOf(data[0],7);return found==2&&data[0][0]==7?7:0;",2);
        yield return Case("zero_size","Unit[] data=new Unit[3];return Array.IndexOf(data,default(Unit))==0&&Array.LastIndexOf(data,default(Unit))==2?7:0;",0,types:"struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}");
        yield return Case("imports","int[] data={7,1,7};return A.IndexOf(data,7)==0&&LastIndexOf(data,7)==2?7:0;",imports:"using System;using A=System.Array;using static System.Array;");
        yield return Case("shadow","int[] data={7};return Array.IndexOf(data,7);",types:"static class Array{public static int IndexOf<T>(T[] data,T value)=>7;}");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("array_middle","int[] data={7,1,7};int trace=0;int found=Array.IndexOf(value:Arg(ref trace,1,7),array:Once(ref data,ref trace),startIndex:Arg(ref trace,3,1),count:Arg(ref trace,4,2));return trace==1234&&found==2?7:0;",methods:trace);
        yield return Case("array_last","int[] data={7,1,7};int trace=0;int found=Array.LastIndexOf(value:Arg(ref trace,1,7),startIndex:Arg(ref trace,3,2),count:Arg(ref trace,4,3),array:Once(ref data,ref trace));return trace==1342&&found==2?7:0;",methods:trace);
        yield return Case("needle_snapshot","int[] data={1,7};int value=7;int found=Array.IndexOf(value:value,array:data,startIndex:value=0,count:2);return found==1&&value==0?7:0;");
        yield return Case("change_before_borrow","int[] data={1};int found=Array.IndexOf(value:Change(ref data),array:data);return found==0&&data[0]==7?7:0;",methods:"static int Change(ref int[] data){data[0]=7;return 7;}");
        yield return Case("read_after_borrow","int[] data={7};return Array.IndexOf(data,Read(in data))==0?7:0;",methods:"static int Read(in int[] data)=>data[0];");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Search_results_match_csharp_and_preserve_resources(string name,string source,int allocations)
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
    [InlineData("IndexOf",0,-1,0)] [InlineData("IndexOf",0,1,0)] [InlineData("IndexOf",1,2,0)]
    [InlineData("IndexOf",1,0,-1)] [InlineData("IndexOf",1,1,1)] [InlineData("IndexOf",1,1,int.MaxValue)]
    [InlineData("LastIndexOf",0,-2,0)] [InlineData("LastIndexOf",0,1,0)] [InlineData("LastIndexOf",0,0,1)]
    [InlineData("LastIndexOf",0,-1,-1)] [InlineData("LastIndexOf",1,-1,0)] [InlineData("LastIndexOf",1,1,0)]
    [InlineData("LastIndexOf",1,0,2)] [InlineData("LastIndexOf",1,0,int.MaxValue)]
    public void Invalid_ranges_match_csharp_failure(string method,int size,int start,int count)
    {
        var source=Source($"int[] data=new int[{size}];return Array.{method}(data,7,{start},{count});");
        var exception=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((exception as TargetInvocationException)?.InnerException??exception);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Argument_failure_precedes_range_validation()
    {
        var source=Source("int[] data={7};return Array.IndexOf(data,Divide(0),-1,0);","static int Divide(int value)=>1/value;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Theory] [InlineData("IndexOf",0,-1)] [InlineData("IndexOf",1,2)]
    [InlineData("LastIndexOf",0,-2)] [InlineData("LastIndexOf",0,1)]
    [InlineData("LastIndexOf",1,-1)] [InlineData("LastIndexOf",1,1)]
    public void Invalid_start_only_overloads_still_check_the_start(string method,int size,int start)
    {
        var source=Source($"int[] data=new int[{size}];return Array.{method}(data,7,{start});");
        var exception=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((exception as TargetInvocationException)?.InnerException??exception);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void A_user_source_path_cannot_gain_the_trusted_open_template_contract()
    {
        var source="namespace System{static class Array{public static int IndexOf<T>(T[] data,T value){ReadOnlySpan<T> view=data;return view.IndexOf(value);}}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3045");
    }

    [Fact]
    public void Snapshots_do_not_write_back_and_empty_queries_still_evaluate_arguments()
    {
        var source=Source("Row[] data={new(){Key=1,Tag=10},new(){Key=7,Tag=20},new(){Key=1,Tag=30}};Row value=new(){Key=7,Tag=40};int a=Array.IndexOf(data,value);int b=Array.LastIndexOf(data,value);int calls=0;int[] empty=Array.Empty<int>();int missing=Array.LastIndexOf(empty,Needle(ref calls));return a==1&&b==1&&data[0].Tag==10&&data[1].Tag==20&&data[2].Tag==30&&value.Tag==40&&missing==-1&&calls==1?7:0;",
            "static int Needle(ref int calls){calls++;return 7;}","struct Row:IEquatable<Row>{public int Key,Tag;public bool Equals(Row other){if(Tag==999){int z=0;return 1/z==0;}bool same=Key==other.Key;Tag=999;other.Tag=888;return same;}}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int[] data={7};int[] moved=data;return Array.IndexOf(data,7);","","","OWN2001")]
    [InlineData("int[] data={7};Span<int> view=data;int found=Array.LastIndexOf(data,7);return found+view[0];","","","OWN2002")]
    [InlineData("int[] data={7};return Array.IndexOf(data,Change(ref data));","static int Change(ref int[] data){data[0]=1;return 1;}","","OWN2002")]
    [InlineData("Row[] data=new Row[0];return Array.IndexOf(data,default(Row));","","struct Row{public int Key;}","SHP3045")]
    [InlineData("Leaf[] data=Array.Empty<Leaf>();return Array.IndexOf(data,new Leaf());","","class Leaf{public int Key;}","SHP3057")]
    [InlineData("return 0;","static int Find<T>(T[] data,T value)=>Array.IndexOf(data,value);","","SHP3057")]
    public void Type_and_borrow_contracts_are_checked(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory] [InlineData("IndexOf")] [InlineData("LastIndexOf")]
    public void Method_groups_preserve_the_borrow_boundary_by_rejection(string method)
    {
        var compilation=FrontendTests.Compile(Source($"Func<int[],int,int> find=Array.{method}<int>;return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3058");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_or_unused_invalid_empty_range(bool invalid)
    {
        var body=invalid?"Unit[] empty=Array.Empty<Unit>();Array.LastIndexOf(empty,default(Unit),0,1);return 1;":"""
            int[] data={7,1,7};int trace=0;
            int found=Array.LastIndexOf(value:Arg(ref trace,1,7),array:Once(ref data,ref trace),startIndex:Arg(ref trace,3,2),count:Arg(ref trace,4,3));
            if(trace!=1234||found!=2||Array.IndexOf(data,7,1,1)!=-1||Find(in data,7)!=0)return 1;
            int[] empty=Array.Empty<int>();if(Array.LastIndexOf(empty,7,-1,0)!=-1||Array.LastIndexOf(empty,7,0,0)!=-1)return 2;
            double[] floating={double.NaN,-0.0,double.NaN,0.0};if(Array.LastIndexOf(floating,double.NaN)!=2||Array.IndexOf(floating,0.0)!=1)return 3;
            byte[] bounded=new byte[35];bounded[0]=7;bounded[34]=7;
            if(Array.IndexOf(bounded,(byte)7,1,33)!=-1||Array.LastIndexOf(bounded,(byte)7,33,33)!=-1)return 8;
            bounded[17]=7;if(Array.IndexOf(bounded,(byte)7,1,33)!=17||Array.LastIndexOf(bounded,(byte)7,33,33)!=17)return 9;
            E[] codes={E.High,E.Low,E.High};if(Array.LastIndexOf(codes,E.High)!=2||Array.IndexOf(codes,E.Low)!=1)return 4;
            Row[] rows={new(){Key=7,Tag=10},new(){Key=1,Tag=20},new(){Key=7,Tag=30}};if(Array.LastIndexOf(rows,new Row{Key=7})!=2||rows[2].Tag!=30)return 5;
            Unit[] units=new Unit[3];return Array.IndexOf(units,default(Unit))==0&&Array.LastIndexOf(units,default(Unit))==2?7:6;
            """;
        var methods="static int Find<T>(in T[] data,T value)where T:unmanaged=>Array.IndexOf(data,value);static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        var compilation=FrontendTests.Compile(Source(body,methods,Row+"enum E:ulong{Low=0,High=ulong.MaxValue}struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"index.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
