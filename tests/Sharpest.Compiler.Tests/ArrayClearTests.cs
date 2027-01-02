using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayClearTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach(var type in new[]{"byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"})
            yield return Case(type,$$"""{{type}}[] data={({{type}})1,({{type}})3,({{type}})7};Array.Clear(data);return data[0]==0&&data[1]==0&&data[2]==0?7:0;""");
        yield return Case("bool","bool[] data={true,true,true};Array.Clear(data,1,2);return data[0]&&!data[1]&&!data[2]?7:0;");
        yield return Case("range","int[] data={99,1,3,7,-99};Array.Clear(data,index:1,length:3);return data[0]==99&&data[1]==0&&data[2]==0&&data[3]==0&&data[4]==-99?7:0;");
        yield return Case("empty_and_end","int[] empty=Array.Empty<int>();int[] single={7};Array.Clear(empty);Array.Clear(empty,0,0);Array.Clear(single,1,0);return single[0];");
        yield return Case("shared_read","int[] data={99,1,3};Array.Clear(data,1,Size(in data)-1);return data[0]==99&&data[1]==0&&data[2]==0?7:0;",methods:"static int Size(in int[] data)=>data.Length;");
        yield return Case("range_snapshot","int[] data={99,1,3,-99};int index=1;Array.Clear(data,index,Reset(ref index));return index==0&&data[0]==99&&data[1]==0&&data[2]==0&&data[3]==-99?7:0;",methods:"static int Reset(ref int index){index=0;return 2;}");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("array_middle","int[] data={99,1,3,-99};int trace=0;Array.Clear(length:Arg(ref trace,1,2),array:Once(ref data,ref trace),index:Arg(ref trace,3,1));return trace==123&&data[0]==99&&data[1]==0&&data[2]==0&&data[3]==-99?7:0;",methods:trace);
        yield return Case("array_last","int[] data={1,3};int trace=0;Array.Clear(index:Arg(ref trace,1,0),length:Arg(ref trace,3,2),array:Once(ref data,ref trace));return trace==132&&data[0]==0&&data[1]==0?7:0;",methods:trace);
        yield return Case("change_before_borrow","int[] data={1,3};Array.Clear(index:Change(ref data),length:2,array:data);return data[0]==0&&data[1]==0?7:0;",methods:"static int Change(ref int[] data){data[0]=9;return 0;}");
        yield return Case("nullable_fields","Row[] data={new(true,7),new(false,null)};Array.Clear(data);return !data[0].Flag.HasValue&&!data[1].Flag.HasValue&&!data[0].Key.HasValue&&!data[1].Key.HasValue?7:0;",types:"readonly record struct Row(bool? Flag,int? Key);");
        yield return Case("nullable_delegate","Func<int>?[] data={static()=>7,null};Array.Clear(data);return data[0] is null&&data[1] is null?7:0;");
        yield return Case("wide","Row[] data={new(){Key=7,A=11,B=13,C=17,D=19},new(){Key=9,A=23,B=29,C=31,D=37}};Array.Clear(data,0,1);return data[0].Key==0&&data[0].A==0&&data[0].B==0&&data[0].C==0&&data[0].D==0&&data[1].Key==9&&data[1].A==23&&data[1].D==37?7:0;",types:"struct Row{public long Key,A,B,C,D;}");
        yield return Case("constructor_not_called","Row[] data={new Row()};Array.Clear(data);return data[0].Key==0?7:0;",types:"struct Row{public int Key;public Row(){Key=7;}}");
        yield return Case("generic","int[] data={99,1,3};Reset(ref data);return data[0]==99&&data[1]==0&&data[2]==0?7:0;",methods:"static void Reset<T>(ref T[] data)where T:unmanaged{Array.Clear(data,1,2);}");
        yield return Case("enum","Code[] data={(Code)ulong.MaxValue,(Code)7};Array.Clear(data);return (ulong)data[0]==0&&(ulong)data[1]==0?7:0;",types:"enum Code:ulong{Seven=7}");
        yield return Case("float_positive_zero","double[] data={double.NaN,-0.0};Array.Clear(data);return BitConverter.DoubleToInt64Bits(data[0])==0&&BitConverter.DoubleToInt64Bits(data[1])==0?7:0;");
        yield return Case("zero_size","Unit[] data=new Unit[3];Array.Clear(data);Array.Clear(data,1,2);return data.Length==3?7:0;",0,types:"struct Unit{}");
        yield return Case("field_and_move","Holder holder=new(){Data=new int[]{7,3}};Array.Clear(holder.Data);int[] moved=holder.Data;return moved[0]==0&&moved[1]==0?7:0;",2,types:"class Holder{public int[] Data;}");
        yield return Case("jagged_row","int[][] data={new int[]{99,7,3},new int[]{11}};Array.Clear(data[0],1,2);return data[0][0]==99&&data[0][1]==0&&data[0][2]==0&&data[1][0]==11?7:0;",3);
        yield return Case("temporary","Array.Clear(new int[]{7,3});return 7;");
        yield return Case("collection_out","int calls=0;Array.Clear(new int[]{Next(out int first,ref calls),Next(out int second,ref calls)});return calls==2&&first==1&&second==2?7:0;",methods:"static int Next(out int value,ref int calls){calls++;value=calls;return value;}");
        yield return Case("type_alias","int[] data={7,3};A.Clear(data);return data[0]==0&&data[1]==0?7:0;",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={7,3};Clear(data);return data[0]==0&&data[1]==0?7:0;",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={1};return Array.Clear<int>(data);",types:"static class Array{public static int Clear<T>(T[] data)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Cleared_values_match_csharp_without_clear_allocations(string name,string source,int allocations)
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
    [InlineData("Span<Func<int>> data=Span<Func<int>>.Empty;data.Clear();","")]
    [InlineData("Span<Row> data=Span<Row>.Empty;data.Clear();","struct Row{public Func<int> Read;}")]
    public void Span_clear_requires_a_legal_default_even_for_empty_views(string body,string types)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 7;",types:types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3005");
    }

    [Theory]
    [InlineData("Func<int>[] data=Array.Empty<Func<int>>();Array.Clear(data);","","SHP3005")]
    [InlineData("Row[] data=Array.Empty<Row>();Array.Clear(data,0,0);","struct Row{public Func<int> Read;}","SHP3005")]
    [InlineData("Leaf[] data=Array.Empty<Leaf>();Array.Clear(data);","class Leaf{public int Key;}","SHP3057")]
    [InlineData("Row[] data=Array.Empty<Row>();Array.Clear(data);","struct Row{public int[] Data;}","SHP3057")]
    [InlineData("int[] data={7};Array.Clear<int>(data);","","SHP1004")]
    [InlineData("int[] data={7};ref readonly int[] read=ref data;Array.Clear(read);","","SHP3006")]
    [InlineData("int[] data={7};ref int item=ref data[0];Array.Clear(data);item=3;","","OWN2002")]
    [InlineData("int[] data={7};ReadOnlySpan<int> read=data;Array.Clear(data,0,0);int item=read[0];","","OWN2002")]
    [InlineData("int[] data={7};int[] moved=data;Array.Clear(data);","","OWN2001")]
    [InlineData("Action<int[]> clear=Array.Clear;","","SHP3058")]
    [InlineData("Action<int[],int,int> clear=Array.Clear;","","SHP3058")]
    public void Invalid_default_ownership_and_signature_contracts_are_rejected(string body,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 0;",types:types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("static void Bad(in int[] data){Array.Clear(data,0,0);}","SHP3006")]
    [InlineData("static void Bad<T>(ref T[] data){Array.Clear(data);}","SHP3057")]
    [InlineData("static int Change(ref int[] data){data[0]=3;return 0;}static void Bad(ref int[] data){Array.Clear(data,Change(ref data),1);}","OWN2002")]
    [InlineData("static int Consume(int[] data)=>data.Length;static void Bad(ref int[] data){Array.Clear(data,0,Consume(data));}","OWN2002")]
    public void Generic_and_argument_effects_preserve_borrow_rules(string methods,string code)
    {
        var compilation=FrontendTests.Compile(Source("return 7;",methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData(-1,0,3)] [InlineData(0,-1,3)] [InlineData(4,0,3)] [InlineData(3,1,3)]
    [InlineData(1,int.MaxValue,3)] [InlineData(1,0,0)] [InlineData(int.MinValue,0,3)] [InlineData(int.MaxValue,int.MaxValue,3)]
    public void Invalid_ranges_panic(int index,int length,int size)
    {
        var source=Source($"int[] data=new int[{size}];Array.Clear(data,{index},{length});return 0;");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<IndexOutOfRangeException>((error as TargetInvocationException)?.InnerException??error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Array.Clear(data,startIndex:0,count:1);")]
    [InlineData("Array.Clear(data,0);")]
    [InlineData("Array.Clear(ref data);")]
    [InlineData("int length;Array.Clear(data,0,length);")]
    public void Invalid_argument_shapes_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Fact]
    public void Argument_panic_precedes_range_validation()
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};Array.Clear(data,-1,Divide(0));return 0;","static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Fact]
    public void A_forged_runtime_path_cannot_gain_the_open_template_contract()
    {
        var source="namespace System{static class Array{public static void Clear<T>(T[] data){Span<T> view=data;view.Clear();}}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3046");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_and_zero_size_range_check(bool invalid)
    {
        var source=invalid
            ? Source("Unit[] data=new Unit[3];Array.Clear(data,int.MaxValue,0);return 7;",types:"struct Unit{}")
            : Source("""
                int[] data=new int[35];for(int i=0;i<data.Length;i++)data[i]=99+i;int trace=0;
                Array.Clear(length:Arg(ref trace,1,33),array:Once(ref data,ref trace),index:Arg(ref trace,3,1));
                if(trace!=123||data[0]!=99||data[34]!=133)return 1;for(int i=1;i<34;i++)if(data[i]!=0)return 2;
                Row[] rows={new(){Key=7,A=11,B=13,C=17,D=19},new(){Key=9}};Array.Clear(rows,0,1);
                if(rows[0].Key!=0||rows[0].A!=0||rows[0].B!=0||rows[0].C!=0||rows[0].D!=0||rows[1].Key!=9)return 3;
                bool?[] flags={true,false};Array.Clear(flags);if(flags[0].HasValue||flags[1].HasValue)return 4;
                double[] bits={-0.0,double.NaN};Array.Clear(bits);if(BitConverter.DoubleToInt64Bits(bits[0])!=0||BitConverter.DoubleToInt64Bits(bits[1])!=0)return 5;
                Func<int>?[] functions={static()=>7,null};Array.Clear(functions);if(functions[0] is not null||functions[1] is not null)return 8;
                Constructed[] created={new Constructed()};Array.Clear(created);if(created[0].Key!=0)return 9;
                Unit[] empty=new Unit[3];Array.Clear(empty,1,2);return empty.Length==3?7:6;
                ""","static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}",
                "struct Row{public long Key,A,B,C,D;}struct Unit{}struct Constructed{public int Key;public Constructed(){Key=7;}}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"clear.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
