using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayFillTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach(var type in new[]{"byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"})
            yield return Case(type,$$"""{{type}}[] data={({{type}})1,({{type}})3,({{type}})9};Array.Fill(data,({{type}})7);return data[0]==7&&data[1]==7&&data[2]==7?7:0;""");
        yield return Case("bool","bool[] data={true,false,true};Array.Fill(data,false,1,2);return data[0]&&!data[1]&&!data[2]?7:0;");
        yield return Case("range","int[] data={99,1,3,5,-99};Array.Fill<int>(data,7,1,3);return data[0]==99&&data[1]==7&&data[2]==7&&data[3]==7&&data[4]==-99?7:0;");
        yield return Case("empty_and_end","int[] empty=Array.Empty<int>();int[] single={7};int calls=0;Array.Fill(empty,Next(ref calls));Array.Fill(empty,Next(ref calls),0,0);Array.Fill(single,Next(ref calls),1,0);return calls==3&&single[0]==7?7:0;",methods:"static int Next(ref int calls){calls++;return 9;}");
        yield return Case("shared_read","int[] data={1,5,3};Array.Fill(data,data[1]+2,0,Size(in data));return data[0]==7&&data[1]==7&&data[2]==7?7:0;",methods:"static int Size(in int[] data)=>data.Length;");
        yield return Case("range_snapshot","int[] data={99,1,3,-99};int index=1;Array.Fill(data,7,index,Reset(ref index));return index==0&&data[0]==99&&data[1]==7&&data[2]==7&&data[3]==-99?7:0;",methods:"static int Reset(ref int index){index=0;return 2;}");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("array_middle","int[] data={99,1,3,-99};int trace=0;Array.Fill(value:Arg(ref trace,1,7),array:Once(ref data,ref trace),count:Arg(ref trace,3,2),startIndex:Arg(ref trace,4,1));return trace==1234&&data[0]==99&&data[1]==7&&data[2]==7&&data[3]==-99?7:0;",methods:trace);
        yield return Case("array_last","int[] data={1,3};int trace=0;Array.Fill(count:Arg(ref trace,1,2),value:Arg(ref trace,3,7),startIndex:Arg(ref trace,4,0),array:Once(ref data,ref trace));return trace==1342&&data[0]==7&&data[1]==7?7:0;",methods:trace);
        yield return Case("change_before_borrow","int[] data={1,3};Array.Fill(value:Change(ref data),array:data);return data[0]==7&&data[1]==7?7:0;",methods:"static int Change(ref int[] data){data[0]=9;return 7;}");
        yield return Case("nullable","int?[] data={1,3};bool?[] flags={true,false};Array.Fill(data,null);Array.Fill<bool?>(flags,false);return !data[0].HasValue&&!data[1].HasValue&&flags[0].HasValue&&!flags[0].Value&&flags[1].HasValue&&!flags[1].Value?7:0;",2);
        yield return Case("record","Row[] data={new(1),new(3),new(9)};Array.Fill(data,new Row(7),0,2);return data[0].Key==7&&data[1].Key==7&&data[2].Key==9?7:0;",types:"readonly record struct Row(int Key);");
        yield return Case("aggregate_snapshot","Row[] data=new Row[2];Row seed=new(){Key=7,Tag=11,A=13,B=17,C=19};Array.Fill(data,seed,Change(ref seed),2);data[0].Key=99;return data[0].Tag==11&&data[1].Key==7&&data[1].A==13&&data[1].B==17&&data[1].C==19&&seed.Key==9?7:0;",methods:"static int Change(ref Row seed){seed.Key=9;return 0;}",types:"struct Row{public long Key,Tag,A,B,C;}");
        yield return Case("enum","Code[] data=new Code[3];Array.Fill(data,(Code)ulong.MaxValue);return (ulong)data[0]==ulong.MaxValue&&(ulong)data[2]==ulong.MaxValue?7:0;",types:"enum Code:ulong{Zero=0}");
        yield return Case("floating_bits","double[] data={1,3};double nan=BitConverter.Int64BitsToDouble(9221120237041090627L);Array.Fill(data,nan);if(BitConverter.DoubleToInt64Bits(data[0])!=9221120237041090627L||BitConverter.DoubleToInt64Bits(data[1])!=9221120237041090627L)return 1;Array.Fill(data,-0.0,1,1);return BitConverter.DoubleToInt64Bits(data[1])==long.MinValue?7:0;");
        yield return Case("zero_size","Unit[] data=new Unit[3];int calls=0;Array.Fill(data,Next(ref calls),1,2);return calls==1&&data.Length==3?7:0;",0,methods:"static Unit Next(ref int calls){calls++;return default;}",types:"struct Unit{}");
        yield return Case("delegate_field","Row[] data={new(){Read=static()=>1},new(){Read=static()=>3}};Array.Fill(data,new Row{Read=static()=>7});return data[0].Read()==7&&data[1].Read()==7?7:0;",types:"struct Row{public Func<int> Read;}");
        yield return Case("generic","int[] data={99,1,3};Fill(ref data,7);return data[0]==99&&data[1]==7&&data[2]==7?7:0;",methods:"static void Fill<T>(ref T[] data,T value)where T:unmanaged{Array.Fill(data,value,1,2);}");
        yield return Case("field_and_move","Holder holder=new(){Data=new int[]{1,3}};Array.Fill(holder.Data,7);int[] moved=holder.Data;return moved[0]==7&&moved[1]==7?7:0;",2,types:"class Holder{public int[] Data;}");
        yield return Case("temporary","Array.Fill(new int[]{1,3},7);return 7;");
        yield return Case("temporary_value_resource","int[] data={1,3};Array.Fill(data,Next());return data[0]==7&&data[1]==7?7:0;",2,methods:"static int Next(){int[] scratch={7};return scratch[0];}");
        yield return Case("collection_out","int calls=0;Array.Fill<int>(array:[Next(out int first,ref calls),Next(out int second,ref calls)],value:7);return calls==2&&first==1&&second==2?7:0;",methods:"static int Next(out int value,ref int calls){calls++;value=calls;return value;}");
        yield return Case("type_alias","int[] data={1,3};A.Fill(data,7);return data[0]==7&&data[1]==7?7:0;",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={1,3};Fill(data,7);return data[0]==7&&data[1]==7?7:0;",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={1};return Array.Fill(data,3);",types:"static class Array{public static int Fill<T>(T[] data,T value)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Filled_values_match_csharp_without_fill_allocations(string name,string source,int allocations)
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
    [InlineData("int[] moved=data;Array.Fill(data,7);","","","OWN2001")]
    [InlineData("ref readonly int[] read=ref data;Array.Fill(read,7);","","","SHP3006")]
    [InlineData("","static void Bad(in int[] data){Array.Fill(data,7,0,0);}","","SHP3006")]
    [InlineData("ref int item=ref data[0];Array.Fill(data,7);item=3;","","","OWN2002")]
    [InlineData("ReadOnlySpan<int> view=data;Array.Fill(data,7,0,0);int first=view[0];","","","OWN2002")]
    [InlineData("Array.Fill(data,Change(ref data));","static int Change(ref int[] data){data[0]=3;return 7;}","","OWN2002")]
    [InlineData("Array.Fill(data,7,0,Consume(data));","static int Consume(int[] data)=>data.Length;","","OWN2002")]
    [InlineData("Leaf[] owned=Array.Empty<Leaf>();Array.Fill(owned,new Leaf());","","class Leaf{public int Key;}","SHP3057")]
    [InlineData("","static void Bad<T>(ref T[] data,T value){Array.Fill(data,value);}","","SHP3057")]
    public void Ownership_and_copy_contracts_are_checked(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;",methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData(-1,0,3)] [InlineData(0,-1,3)] [InlineData(4,0,3)] [InlineData(3,1,3)]
    [InlineData(1,int.MaxValue,3)] [InlineData(1,0,0)] [InlineData(int.MinValue,0,3)] [InlineData(int.MaxValue,int.MaxValue,3)]
    public void Invalid_ranges_panic_after_arguments(int start,int count,int size)
    {
        var source=Source($"int[] data=new int[{size}];Array.Fill(data,7,{start},{count});return 0;");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException??error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("范围越界",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Array.Fill(data,7,index:0,count:1);")]
    [InlineData("Array.Fill(data,7,0);")]
    [InlineData("Array.Fill(ref data,7);")]
    [InlineData("int count;Array.Fill(data,7,0,count);")]
    [InlineData("Action<int[],int> fill=Array.Fill<int>;")]
    [InlineData("Action<int[],int,int,int> fill=Array.Fill;")]
    public void Invalid_argument_shapes_and_method_groups_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Fact]
    public void Argument_panic_precedes_range_validation()
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};Array.Fill(data,7,-1,Divide(0));return 0;","static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Fact]
    public void A_forged_runtime_path_cannot_gain_the_open_template_contract()
    {
        var source="namespace System{static class Array{public static void Fill<T>(T[] data,T value){Span<T> view=data;view.Fill(value);}}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3046");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_and_zero_size_range_check(bool invalid)
    {
        var source=invalid
            ? Source("Unit[] data=new Unit[3];Array.Fill(data,default(Unit),int.MaxValue,0);return 7;",types:"struct Unit{}")
            : Source("""
                int[] data={99,1,3,5,-99};int trace=0;
                Array.Fill(value:Arg(ref trace,1,7),array:Once(ref data,ref trace),count:Arg(ref trace,3,3),startIndex:Arg(ref trace,4,1));
                if(trace!=1234||data[0]!=99||data[1]!=7||data[2]!=7||data[3]!=7||data[4]!=-99)return 1;
                Row seed=new(){Key=7,A=11,B=13,C=17,D=19};Row[] rows=new Row[2];Array.Fill(rows,seed);rows[0].Key=9;
                if(rows[1].Key!=7||rows[1].A!=11||rows[1].B!=13||rows[1].C!=17||rows[1].D!=19)return 2;
                bool?[] flags={true,false};Array.Fill<bool?>(flags,null);if(flags[0].HasValue||flags[1].HasValue)return 3;
                double[] bits=new double[2];Array.Fill(bits,-0.0);if(BitConverter.DoubleToInt64Bits(bits[1])!=long.MinValue)return 4;
                Unit[] empty=new Unit[3];int calls=0;Array.Fill(empty,Next(ref calls),1,2);
                return calls==1?7:5;
                ""","static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+2;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}static Unit Next(ref int calls){calls++;return default;}",
                "struct Row{public long Key,A,B,C,D;}struct Unit{}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"fill.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
