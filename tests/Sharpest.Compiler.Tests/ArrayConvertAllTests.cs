using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayConvertAllTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=2,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("inference","int[] data={1,3,7};var mapped=Array.ConvertAll(data,static x=>x*2);return mapped.Length==3&&mapped[0]==2&&mapped[2]==14&&data[2]==7?7:0;");
        yield return Case("explicit_types","short[] data={1,7};byte[] mapped=Array.ConvertAll<short,byte>(data,static x=>(byte)x);return mapped.Length==2&&mapped[1]==7?7:0;");
        yield return Case("bool","bool[] data={false,true};var mapped=Array.ConvertAll(data,static x=>x?7:0);return mapped[0]==0&&mapped[1]==7?7:0;");
        yield return Case("wide_numbers","ulong[] data={0UL,18446744073709551615UL};var mapped=Array.ConvertAll(data,static x=>x>>63);return mapped[0]==0UL&&mapped[1]==1UL?7:0;");
        yield return Case("owned_objects","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>new Leaf{Key=x});data[0]=99;return mapped[0].Key==1&&mapped[1].Key==7?7:0;",4,types:"class Leaf{public int Key;}");
        yield return Case("owned_structs","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>new Row{Item=new Leaf{Key=x}});return mapped[1].Item.Key;",4,types:"class Leaf{public int Key;}struct Row{public Leaf Item;}");
        yield return Case("owned_strings","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>$\"{x}\");return mapped[0]==\"1\"&&mapped[1]==\"7\"?7:0;",4);
        yield return Case("owned_arrays","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>new int[]{x});mapped[0][0]=9;return mapped[1][0]==7&&data[0]==1?7:0;",4);
        yield return Case("delegate_outputs","int[] data={1,7};var mapped=Array.ConvertAll(data,Make);return mapped[0]()==7&&mapped[1]()==7?7:0;",methods:"static Func<int> Make(int ignored)=>static()=>7;");
        yield return Case("delegate_inputs","Func<int>[] data={static()=>1,static()=>7};var mapped=Array.ConvertAll(data,static x=>x());return mapped[0]==1&&mapped[1]==7?7:0;");
        yield return Case("record_inputs","Row[] data={new(1,true),new(7,false)};var mapped=Array.ConvertAll(data,static x=>x.Key);return mapped[1]==7&&data[0].Active?7:0;",types:"readonly record struct Row(int Key,bool Active);");
        yield return Case("mutable_copy_inputs","Row[] data={new(){Key=7}};var mapped=Array.ConvertAll(data,static x=>{x.Key=3;return x.Key;});return mapped[0]==3&&data[0].Key==7?7:0;",types:"struct Row{public int Key;}");
        yield return Case("wide_outputs","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>new Row{Key=x,A=11,B=13,C=17,D=19});return mapped[0].Key==1&&mapped[1].Key==7&&mapped[1].D==19?7:0;",types:"struct Row{public long Key,A,B,C,D;}");
        yield return Case("nullable_niche","int[] data={1,7};var mapped=Array.ConvertAll<int,bool?>(data,static x=>x==1?(bool?)null:false);return mapped[0] is null&&mapped[1]==false?7:0;");
        yield return Case("zero_size_input","Unit[] data=new Unit[3];var mapped=Array.ConvertAll(data,static x=>7);return mapped.Length==3&&mapped[2]==7?7:0;",1,types:"struct Unit{}");
        yield return Case("zero_size_output","int[] data={1,7};var mapped=Array.ConvertAll(data,static x=>new Unit());return mapped.Length==2?7:0;",1,types:"struct Unit{}");
        yield return Case("zero_size_callback_effects","int[] data={1,7};Array.ConvertAll(data,static x=>{Leaf probe=new(){Key=x};return new Unit();});return 7;",3,types:"class Leaf{public int Key;}struct Unit{}");
        yield return Case("empty_factory","int[] data=Array.Empty<int>();int calls=0;var mapped=Array.ConvertAll(data,Build(ref calls));return calls==1&&mapped.Length==0?7:0;",0,
            "static Converter<int,Leaf> Build(ref int calls){calls++;return static x=>new Leaf{Key=1/x};}","class Leaf{public int Key;}");
        yield return Case("readonly_generic","short[] data={1,7};ref readonly short[] read=ref data;Converter<short,Leaf> create=static x=>new(){Key=x};var mapped=Map(in read,create);data[1]=3;return mapped[1].Key;",4,
            "static U[] Map<T,U>(in T[] data,Converter<T,U> converter)where T:unmanaged=>Array.ConvertAll(data,converter);","class Leaf{public int Key;}");
        yield return Case("generic_method_group","int[] data={1,7};var mapped=Array.ConvertAll(data,Identity);return mapped[1];",methods:"static T Identity<T>(T value)=>value;");
        yield return Case("explicit_lambda_result","int[] data={7};var mapped=Array.ConvertAll(data,short (int x)=>(short)x);return mapped[0];");
        yield return Case("target_typed_output","int[] data={7};var mapped=Array.ConvertAll<int,Leaf>(data,static x=>new(){Key=x});return mapped[0].Key;",3,types:"class Leaf{public int Key;}");
        yield return Case("replace_source","int[] data={6};data=Array.ConvertAll(data,static x=>x+1);return data[0];");
        yield return Case("independent_move","int[] data={7};var mapped=Array.ConvertAll(data,static x=>x);data[0]=1;mapped[0]=3;int[] moved=data;return moved[0]==1&&mapped[0]==3?7:0;");
        yield return Case("temporary_source","var mapped=Array.ConvertAll(Make(),static x=>new Leaf{Key=x});return mapped[0].Key;",3,"static int[] Make()=>new int[]{7};","class Leaf{public int Key;}");
        yield return Case("ignored_owned_output","int[] data={1,7};Array.ConvertAll(data,static x=>new Leaf{Key=x});return data.Length==2?7:0;",4,types:"class Leaf{public int Key;}");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static Converter<int,int> Build(ref int trace){trace=trace*10+2;return static x=>x;}";
        yield return Case("source_first","int[] data={7};int trace=0;var mapped=Array.ConvertAll(Once(ref data,ref trace),Build(ref trace));return trace==12?mapped[0]:0;",methods:trace);
        yield return Case("source_last","int[] data={7};int trace=0;var mapped=Array.ConvertAll(converter:Build(ref trace),array:Once(ref data,ref trace));return trace==21?mapped[0]:0;",methods:trace);
        yield return Case("before_borrow_mutation","int[] data={1};var mapped=Array.ConvertAll(converter:Build(ref data),array:data);return mapped[0];",methods:"static Converter<int,int> Build(ref int[] data){data[0]=7;return static x=>x;}");
        yield return Case("shared_factory","int[] data={7};var mapped=Array.ConvertAll(data,Build(in data));return mapped[0];",methods:"static Converter<int,int> Build(in int[] data)=>data.Length==1?Identity:Zero;static int Identity(int x)=>x;static int Zero(int x)=>0;");
        yield return Case("nested_mapping","int[] data={1,7};var mapped=Array.ConvertAll(data,Map);return mapped[0][0]==2&&mapped[1][0]==8?7:0;",6,"static int[] Map(int x){int[] one={x};return Array.ConvertAll(one,static y=>y+1);}");
        yield return Case("alias","int[] data={7};var mapped=A.ConvertAll(data,static x=>x);return mapped[0];",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={7};var mapped=ConvertAll(data,static x=>x);return mapped[0];",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={1};return Array.ConvertAll(data,static x=>x);",1,types:"static class Array{public static int ConvertAll<T,U>(T[] data,Converter<T,U> converter)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Mapped_arrays_match_csharp_with_one_result_buffer(string name,string source,int allocations)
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

    [Fact]
    public void Result_buffer_reserves_exact_storage_without_reallocation()
    {
        var source=Source("long[] data={1L,3L,7L};var mapped=Array.ConvertAll(data,static x=>new Row{Key=x,A=11,B=13,C=17,D=19});return mapped.Length==3&&mapped[2].Key==7?7:0;",types:"struct Row{public long Key,A,B,C,D;}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(2,result.AllocationCount);
        Assert.Equal(2,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        Assert.Equal(3*(8+40),result.TotalAllocatedPayloadBytes);
    }

    [Theory]
    [InlineData("Array.ConvertAll(data,Build(ref data));","static Converter<int,int> Build(ref int[] data){data[0]=3;return static x=>x;}","OWN2002")]
    [InlineData("Array.ConvertAll(data,Consume(data));","static Converter<int,int> Consume(int[] data)=>static x=>x;","OWN2002")]
    [InlineData("ref int item=ref data[0];Array.ConvertAll(data,static x=>x);item=3;","","OWN2002")]
    [InlineData("int[] moved=data;Array.ConvertAll(data,static x=>x);","","OWN2001")]
    [InlineData("Converter<int,int> map;Array.ConvertAll(data,map);","","SHP2001")]
    [InlineData("Func<int[],Converter<int,int>,int[]> map=Array.ConvertAll<int,int>;","","SHP3058")]
    [InlineData("","static U[] Bad<T,U>(T[] data,Converter<T,U> converter)=>Array.ConvertAll(data,converter);","SHP3057")]
    public void Source_ownership_and_unproven_input_capabilities_are_checked(string body,string methods,string code)
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;",methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("Array.ConvertAll(data,null);")]
    [InlineData("Func<int,int> map=static x=>x;Array.ConvertAll(data,map);")]
    [InlineData("int add=1;Array.ConvertAll(data,x=>x+add);")]
    [InlineData("Array.ConvertAll<int>(data,static x=>x);")]
    [InlineData("Array.ConvertAll(ref data,static x=>x);")]
    [InlineData("Array.ConvertAll(data,map:static x=>x);")]
    public void Invalid_signature_predicate_identity_and_captures_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Fact]
    public void Owned_inputs_and_nested_list_outputs_preserve_existing_element_rules()
    {
        var owned=FrontendTests.Compile(Source("Leaf[] data=Array.Empty<Leaf>();var mapped=Array.ConvertAll(data,static x=>7);return mapped.Length;",types:"class Leaf{public int Key;}"));
        Assert.False(owned.Success);
        Assert.Contains(owned.Diagnostics,diagnostic=>diagnostic.Code=="SHP3057");
        var nested=FrontendTests.Compile(Source("int[] data={7};var mapped=Array.ConvertAll(data,static x=>new System.Collections.Generic.List<int>());return mapped.Length;"));
        Assert.False(nested.Success);
        Assert.Contains(nested.Diagnostics,diagnostic=>diagnostic.Code=="SHP3012");
    }

    [Fact]
    public void Forged_runtime_paths_do_not_grant_copy_input_proofs()
    {
        var source="namespace System{static class Array{public static U[] ConvertAll<T,U>(T[] array,Converter<T,U> converter)=>new U[]{converter(array[0])};}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3014");
    }

    [Theory] [InlineData("0,int.MinValue","DivideByZeroException","除数为零")] [InlineData("int.MinValue,0","OverflowException","溢出")]
    public void Callbacks_execute_in_array_order(string elements,string exception,string message)
    {
        var source=Source("int[] data={"+elements+"};var mapped=Array.ConvertAll(data,Map);return mapped.Length;","static int Map(int x){if(x==0)return 1/x;return checked(-x);}");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception,((error as TargetInvocationException)?.InnerException??error).GetType().Name);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains(message,Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_owned_results_and_ignored_callback_effects(bool panic)
    {
        var source=panic
            ? Source("int[] data={0};Array.ConvertAll(data,static x=>new Unit(1/x));return 7;",types:"struct Unit{public Unit(int ignored){}}")
            : Source("""
                int[] data={1,3,7};int trace=0;var mapped=Array.ConvertAll(converter:Build(ref trace),array:Once(ref data,ref trace));
                if(trace!=21||mapped.Length!=3||mapped[0].Key!=1||mapped[2].Key!=7||data[2]!=7)return 1;
                var wide=Array.ConvertAll(data,static x=>new Row{Key=x,A=11,B=13,C=17,D=19});if(wide[2].Key!=7||wide[2].D!=19)return 2;
                var jagged=Array.ConvertAll(data,static x=>new int[]{x});if(jagged[2][0]!=7)return 3;
                Func<int>[] functions=Array.ConvertAll(data,Make);if(functions[2]()!=7)return 4;
                bool?[] flags=Array.ConvertAll<int,bool?>(data,static x=>x==1?(bool?)null:false);if(flags[0] is not null||flags[2]!=false)return 5;
                var empty=Array.ConvertAll(Array.Empty<int>(),static x=>new Leaf{Key=1/x});if(empty.Length!=0)return 6;
                Unit[] zero=Array.ConvertAll(data,static x=>new Unit());if(zero.Length!=3)return 8;
                data[0]=99;return mapped[0].Key==1?7:9;
                ""","static Func<int> Make(int ignored)=>static()=>7;static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static Converter<int,Leaf> Build(ref int trace){trace=trace*10+2;return static x=>new Leaf{Key=x};}",
                "class Leaf{public int Key;}struct Row{public long Key,A,B,C,D;}struct Unit{}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        if(!panic)Assert.Equal(7,compilation.InterpretWithResources().ExitCode);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"array-convert.exe"),optimize:true);
        Assert.Equal(panic?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
