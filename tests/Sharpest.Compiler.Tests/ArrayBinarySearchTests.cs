using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayBinarySearchTests
{
    private const string Row = "struct Row:IComparable<Row>{public int Key,Tag;public readonly int CompareTo(Row other)=>Key<other.Key?int.MinValue:Key>other.Key?int.MaxValue:0;}";
    private static string Source(string body, string methods = "", string types = "", string imports = "using System;") =>
        imports + types + "static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "", string imports = "using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach(var type in new[]{"byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"})
            yield return Case(type,$$"""{{type}}[] values={({{type}})1,({{type}})3,({{type}})7};return Array.BinarySearch(values,({{type}})3)==1&&Array.BinarySearch<{{type}}>(values,({{type}})5)==~2&&values[0]==1?7:0;""");
        yield return Case("bool","bool[] values={false,false,true};return Array.BinarySearch(values,true)==2&&Array.BinarySearch(values,2,0,false)==~2?7:0;");
        yield return Case("range","int[] values={99,1,3,7,-99};return Array.BinarySearch(values,1,3,3)==2&&Array.BinarySearch(values,1,3,5)==~3&&Array.BinarySearch(values,1,3,0)==~1&&Array.BinarySearch(values,1,3,9)==~4&&values[0]==99&&values[4]==-99?7:0;");
        yield return Case("empty","int[] values=Array.Empty<int>();return Array.BinarySearch(values,7)==~0&&Array.BinarySearch(values,0,0,7)==~0?7:0;",0);
        yield return Case("end_zero","int[] values={1,3,7};return Array.BinarySearch(values,values.Length,0,7)==~3?7:0;");
        yield return Case("duplicates","int[] values={1,3,3,3,7};int found=Array.BinarySearch(values,3);return found>=1&&found<=3&&values[found]==3?7:0;");
        yield return Case("named_snapshot","int[] values={99,1,3,7,88};int value=3;int found=Array.BinarySearch(value:value,array:values,index:value=1,length:3);return value==1&&found==2?7:0;");
        const string trace = "static ref int[] Once(ref int[] values,ref int trace){trace=trace*10+2;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("array_middle","int[] values={1,3,7};int trace=0;int found=Array.BinarySearch(length:Arg(ref trace,1,3),array:Once(ref values,ref trace),index:Arg(ref trace,3,0),value:Arg(ref trace,4,3));return trace==1234&&found==1?7:0;",methods:trace);
        yield return Case("array_last","int[] values={1,3,7};int trace=0;int found=Array.BinarySearch(value:Arg(ref trace,1,3),index:Arg(ref trace,3,0),length:Arg(ref trace,4,3),array:Once(ref values,ref trace));return trace==1342&&found==1?7:0;",methods:trace);
        yield return Case("value_first","int[] values={1,3,7};int trace=0;int found=Array.BinarySearch(value:Arg(ref trace,1,3),array:Once(ref values,ref trace));return trace==12&&found==1?7:0;",methods:trace);
        yield return Case("change_before_borrow","int[] values={1,3,7};int found=Array.BinarySearch(value:Change(ref values),array:values);return found==0&&values[0]==2?7:0;",methods:"static int Change(ref int[] data){data[0]=2;return 2;}");
        yield return Case("readonly_parameter","int[] values={1,3,7};return Find(in values)==1&&values[2]==7?7:0;",methods:"static int Find(in int[] data)=>Array.BinarySearch(data,3);");
        yield return Case("readonly_alias","int[] values={1,3,7};ref readonly int[] alias=ref values;return Array.BinarySearch(alias,0,3,3)==1?7:0;");
        yield return Case("shared_view","int[] values={1,3,7};ReadOnlySpan<int> view=values;int found=Array.BinarySearch(values,3);return found==1&&view[0]==1?7:0;");
        yield return Case("shared_argument","int[] values={1,3,7};return Array.BinarySearch(values,0,values.Length,Read(in values))==1?7:0;",methods:"static int Read(in int[] data)=>data[1];");
        yield return Case("query_then_mutate","int[] values={1,3,7};int found=Array.BinarySearch(values,3);Array.Reverse(values);return found==1&&values[0]==7?7:0;");
        yield return Case("query_then_move","int[] values={1,3,7};int found=Array.BinarySearch(values,5);int[] moved=values;return found==~2&&moved[2]==7?7:0;");
        yield return Case("temporary","return Array.BinarySearch(new int[]{1,3,7},3)==1?7:0;");
        yield return Case("field","Holder holder=new(){Values=new int[]{1,3,7}};return Array.BinarySearch(holder.Values,3)==1?7:0;",2,types:"class Holder{public int[] Values;}");
        yield return Case("row","int[][] values={new int[]{1,3,7},new int[]{99}};return Array.BinarySearch(values[0],1,2,5)==~2&&values[1][0]==99?7:0;",3);
        yield return Case("comparable","Row[] values={new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=7,Tag=70}};return Array.BinarySearch(values,new Row{Key=3})==1&&Array.BinarySearch(values,1,2,new Row{Key=5})==~2&&values[1].Tag==30?7:0;",types:Row);
        yield return Case("generic_scalar","int[] values={1,3,7};return Find(in values,3)==1?7:0;",methods:"static int Find<T>(in T[] data,T value)where T:unmanaged=>Array.BinarySearch(data,value);");
        yield return Case("generic_comparable","Row[] values={new(){Key=1},new(){Key=3},new(){Key=7}};return Find(in values,new Row{Key=3})==1?7:0;",methods:"static int Find<T>(in T[] data,T value)where T:unmanaged,IComparable<T> =>Array.BinarySearch<T>(value:value,length:data.Length,array:data,index:0);",types:Row);
        yield return Case("zero_size","Unit[] values=new Unit[3];int found=Array.BinarySearch(values,default(Unit));return found>=0&&found<3&&Array.BinarySearch(values,3,0,default(Unit))==~3?7:0;",0,types:"struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}");
        yield return Case("empty_argument","int calls=0;int found=Array.BinarySearch(Array.Empty<int>(),Next(ref calls));return found==~0&&calls==1?7:0;",0,"static int Next(ref int calls){calls++;return 7;}");
        yield return Case("floating_order","double[] values={double.NaN,double.NegativeInfinity,-0.0,0.0,double.PositiveInfinity};int zero=Array.BinarySearch(values,0.0);return Array.BinarySearch(values,double.NaN)==0&&Array.BinarySearch(values,double.NegativeInfinity)==1&&zero>=2&&zero<=3&&Array.BinarySearch(values,1.0)==~4?7:0;");
        yield return Case("alias","int[] values={1,3,7};return A.BinarySearch(values,3)==1?7:0;",imports:"using A=System.Array;");
        yield return Case("static_import","int[] values={1,3,7};return BinarySearch(values,3)==1?7:0;",imports:"using static System.Array;");
        yield return Case("qualified","int[] values={1,3,7};return global::System.Array.BinarySearch(values,3)==1?7:0;",imports:"");
        yield return Case("source_shadow","int[] values={1};return Array.BinarySearch(values,3);",types:"static class Array{public static int BinarySearch<T>(T[] values,T value)=>7;}");
        yield return Case("value_shadow","Reader Array=default;return Array.BinarySearch(3);",0,types:"struct Reader{public readonly int BinarySearch(int value)=>value+4;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Queries_match_csharp_and_preserve_resources(string name,string source,int allocations)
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
    [InlineData("int[] moved=values;int found=Array.BinarySearch(values,7);","","","OWN2001")]
    [InlineData("Span<int> view=values;int found=Array.BinarySearch(values,0,0,7);int read=view[0];","","","OWN2002")]
    [InlineData("Span<int> writable=values;ReadOnlySpan<int> read=writable;int found=Array.BinarySearch(values,7);int last=read[0];","","","OWN2002")]
    [InlineData("int found=Array.BinarySearch(values,Change(ref values));","static int Change(ref int[] data){data[0]=1;return 1;}","","OWN2002")]
    [InlineData("int found=Array.BinarySearch(values,0,1,Consume(values));","static int Consume(int[] data)=>data[0];","","OWN2002")]
    [InlineData("Box[] data=new Box[0];int found=Array.BinarySearch(data,default(Box));","","struct Box{public int Key;}","SHP3045")]
    [InlineData("Leaf[] data=Array.Empty<Leaf>();int found=Array.BinarySearch(data,new Leaf());","","class Leaf{public int Key;}","SHP3057")]
    [InlineData("","static int Bad<T>(in T[] data,T value)=>Array.BinarySearch(data,value);","","SHP3057")]
    public void Ownership_and_element_constraints_are_enforced(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("int[] values={7};"+body+"return 0;",methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("Array.BinarySearch(values);")]
    [InlineData("Array.BinarySearch(values,7,null);")]
    [InlineData("Array.BinarySearch(values,index:0,count:1,value:7);")]
    [InlineData("Array.BinarySearch(values,item:7);")]
    [InlineData("Array.BinarySearch(ref values,7);")]
    [InlineData("Array.BinarySearch(values,0,true,7);")]
    public void Unknown_overloads_and_shapes_are_rejected(string body)=>Assert.False(FrontendTests.Compile(Source("int[] values={7};"+body+"return 0;")).Success);

    [Theory]
    [InlineData("Func<int[],int,int> search=Array.BinarySearch<int>;")]
    [InlineData("Func<int[],int,int,int,int> search=Array.BinarySearch<int>;")]
    public void Method_groups_cannot_lose_the_read_borrow_contract(string body)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3058");
    }

    [Theory] [InlineData(-1,0,3)] [InlineData(0,-1,3)] [InlineData(4,0,3)]
    [InlineData(3,1,3)] [InlineData(1,int.MaxValue,3)] [InlineData(1,0,0)]
    public void Invalid_ranges_panic(int index,int length,int size)
    {
        var source=Source($"int[] values=new int[{size}];return Array.BinarySearch(values,{index},{length},7);");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException??error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Argument_failure_precedes_range_validation()
    {
        var compilation=FrontendTests.Compile(Source("int[] values={7};return Array.BinarySearch(values,-1,1,Divide(0));","static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Fact]
    public void Comparable_uses_fresh_midpoint_snapshots_and_preserves_the_needle()
    {
        var source=Source("Row[] values={new(){Key=1,Tag=10},new(){Key=3,Tag=30},new(){Key=7,Tag=70}};Row needle=new(){Key=5,Tag=50};int found=Array.BinarySearch(values,needle);return found==~2&&needle.Tag==50&&values[0].Tag==10&&values[1].Tag==30&&values[2].Tag==70?7:0;",
            types:"struct Row:IComparable<Row>{public int Key,Tag;public int CompareTo(Row other){if(Tag==999){int zero=0;return 1/zero;}int result=Key<other.Key?-1:Key>other.Key?1:0;Tag=999;other.Tag=888;return result;}}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData("global using A=System.Array;","A.BinarySearch(values,3)")]
    [InlineData("global using static System.Array;","BinarySearch(values,3)")]
    public void Global_imports_resolve_across_files(string imports,string call)
    {
        var compilation=Compilation.Create([new SourceFile("imports.sp",imports),new SourceFile("main.sp","static class Program{static int Main(){int[] values={1,3,7};return "+call+"==1?7:0;}}")]);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void A_user_source_path_cannot_gain_the_facade_template_contract()
    {
        var source="namespace System{static class Array{public static int BinarySearch<T>(T[] data,T value){ReadOnlySpan<T> view=data;return view.BinarySearch(value);}}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3045");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_or_invalid_range(bool invalid)
    {
        var body=invalid?"Unit[] values=new Unit[2];Array.BinarySearch(values,2,1,default(Unit));return 1;":"""
            int[] values={99,1,3,7,-99};
            if(Array.BinarySearch(values,1,3,3)!=2||Array.BinarySearch(values,1,3,5)!=~3||Array.BinarySearch(values,5,0,7)!=~5)return 1;
            int trace=0;int found=Array.BinarySearch(length:Arg(ref trace,1,3),array:Once(ref values,ref trace),index:Arg(ref trace,3,1),value:Arg(ref trace,4,3));
            if(trace!=1234||found!=2)return 2;
            Row[] rows={new(){Key=1},new(){Key=3},new(){Key=7}};
            if(Find(in rows,new Row{Key=5})!=~2)return 3;
            double[] floating={double.NaN,double.NegativeInfinity,0.0,double.PositiveInfinity};
            if(Array.BinarySearch(floating,double.NaN)!=0||Array.BinarySearch(floating,1.0)!=~3)return 4;
            Unit[] zero=new Unit[3];if(Array.BinarySearch(zero,3,0,default(Unit))!=~3)return 5;
            int[] empty=Array.Empty<int>();return Array.BinarySearch(empty,7)==~0?7:6;
            """;
        var methods="static int Find<T>(in T[] data,T value)where T:unmanaged,IComparable<T> =>Array.BinarySearch(data,value);static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        var compilation=FrontendTests.Compile(Source(body,methods,Row+"struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"search.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
