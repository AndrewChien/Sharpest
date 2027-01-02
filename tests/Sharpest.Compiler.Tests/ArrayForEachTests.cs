using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayForEachTests
{
    private static string Source(string body,string methods="",string types="",string imports="using System;") =>
        imports+"class Leaf{public int Key;}"+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=1,string methods="",string types="",string imports="using System;") =>
        [name,Source(body,methods,types,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach(var type in new[]{"byte","int","long","ulong","nint","float","double"})
            yield return Case(type,$$"""{{type}}[] data={({{type}})1,({{type}})7};Array.ForEach(data,static x=>{Leaf probe=new(){Key=(int)x};int check=7/probe.Key;});return data[1]==7?7:0;""",3);
        yield return Case("bool","bool[] data={true,false};Array.ForEach<bool>(data,static x=>{Leaf probe=new(){Key=x?1:7};});return data[0]&&!data[1]?7:0;",3);
        yield return Case("empty_factory","int[] data=Array.Empty<int>();int calls=0;Array.ForEach(data,Build(ref calls));return calls==1?7:0;",0,"static Action<int> Build(ref int calls){calls++;return static x=>{int fail=1/x;};}");
        yield return Case("mutable_copy","Row[] data={new(){Key=7}};Array.ForEach(data,static x=>x.Key++);return data[0].Key;",types:"struct Row{public int Key;}");
        yield return Case("wide_copy","Row[] data={new(){Key=7,A=11,B=13,C=17,D=19}};Array.ForEach(data,static x=>{Leaf probe=new(){Key=(int)x.D};x.Key=99;});return data[0].Key==7&&data[0].D==19?7:0;",2,types:"struct Row{public long Key,A,B,C,D;}");
        yield return Case("nullable_niche","bool?[] data={true,null,false};Array.ForEach(data,static x=>{Leaf probe=new(){Key=x.HasValue?7:1};});return data[1] is null?7:0;",4);
        yield return Case("record","Row[] data={new(1,true),new(7,false)};Array.ForEach(data,static x=>{Leaf probe=new(){Key=x.Key};});return data[1].Key;",3,types:"readonly record struct Row(int Key,bool Active);");
        yield return Case("delegate_elements","Func<int>[] data={static()=>1,static()=>7};Array.ForEach(data,static read=>{Leaf probe=new(){Key=read()};});return data.Length==2?7:0;",3);
        yield return Case("required_delegate_field","Row[] data={new(){Read=static()=>7}};Array.ForEach(data,static x=>{Leaf probe=new(){Key=x.Read()};});return data.Length==1?7:0;",2,types:"struct Row{public Func<int> Read;}");
        yield return Case("zero_size_effects","Unit[] data=new Unit[5];Array.ForEach(data,static x=>{Leaf probe=new(){Key=7};});return data.Length==5?7:0;",5,types:"struct Unit{}");
        yield return Case("readonly_generic","short[] data={1,7};ref readonly short[] read=ref data;Each(in read,static x=>{Leaf probe=new(){Key=x};});return data[1];",3,"static void Each<T>(in T[] data,Action<T> action)where T:unmanaged=>Array.ForEach(data,action);");
        yield return Case("method_group","int[] data={1,7};Array.ForEach(data,Visit);return data[1];",3,"static void Visit(int x){Leaf probe=new(){Key=x};}");
        yield return Case("generic_method_group","int[] data={1,7};Array.ForEach(data,Ignore);return data[1];",methods:"static void Ignore<T>(T value){}");
        yield return Case("temporary","Array.ForEach(Make(),static x=>{Leaf probe=new(){Key=x};});return 7;",2,"static int[] Make()=>new int[]{7};");
        yield return Case("move_after","int[] data={7};Array.ForEach(data,static x=>{});data[0]=3;int[] moved=data;return moved[0]==3?7:0;");
        const string trace="static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static Action<int> Build(ref int trace){trace=trace*10+2;return static x=>{};}";
        yield return Case("source_first","int[] data={7};int trace=0;Array.ForEach(Once(ref data,ref trace),Build(ref trace));return trace==12?7:0;",methods:trace);
        yield return Case("source_last","int[] data={7};int trace=0;Array.ForEach(action:Build(ref trace),array:Once(ref data,ref trace));return trace==21?7:0;",methods:trace);
        yield return Case("before_source_mutation","int[] data={1};Array.ForEach(action:Build(ref data),array:data);return data[0];",methods:"static Action<int> Build(ref int[] data){data[0]=7;return static x=>{};}");
        yield return Case("action_snapshot","int[] data={7};Action<int> action=Good;Array.ForEach(action:action,array:Change(ref data,ref action));return 7;",2,
            "static void Good(int x){Leaf probe=new(){Key=x};}static void Bad(int x){int zero=0;int fail=1/zero;}static ref int[] Change(ref int[] data,ref Action<int> action){action=Bad;return ref data;}");
        yield return Case("shared_factory","int[] data={7};Array.ForEach(data,Build(in data));return data[0];",methods:"static Action<int> Build(in int[] data)=>Ignore;static void Ignore(int x){}");
        yield return Case("nested_callback","int[] data={1,7};Array.ForEach(data,Visit);return data[1];",5,"static void Visit(int x){int[] inner={x};Array.ForEach(inner,static y=>{Leaf probe=new(){Key=y};});}");
        yield return Case("alias","int[] data={7};A.ForEach(data,static x=>{});return data[0];",imports:"using A=System.Array;");
        yield return Case("static_import","int[] data={7};ForEach(data,static x=>{});return data[0];",imports:"using static System.Array;");
        yield return Case("source_shadow","int[] data={1};return Array.ForEach(data,static x=>{});",types:"static class Array{public static int ForEach<T>(T[] data,Action<T> action)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Visits_match_csharp_without_traversal_allocations(string name,string source,int allocations)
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
    [InlineData("Array.ForEach(data,Build(ref data));","static Action<int> Build(ref int[] data){data[0]=3;return static x=>{};}","","OWN2002")]
    [InlineData("Array.ForEach(data,Consume(data));","static Action<int> Consume(int[] data)=>static x=>{};","","OWN2002")]
    [InlineData("ref int first=ref data[0];Array.ForEach(data,static x=>{});first=3;","","","OWN2002")]
    [InlineData("int[] moved=data;Array.ForEach(data,static x=>{});","","","OWN2001")]
    [InlineData("Action<int> action;Array.ForEach(data,action);","","","SHP2001")]
    [InlineData("Leaf[] owned=Array.Empty<Leaf>();Array.ForEach(owned,static x=>{});","","","SHP3057")]
    [InlineData("","static void Bad<T>(T[] data,Action<T> action)=>Array.ForEach(data,action);","","SHP3057")]
    [InlineData("Action<int[],Action<int>> each=Array.ForEach<int>;","","","SHP3058")]
    public void Ownership_copy_and_method_group_boundaries_are_checked(string body,string methods,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;",methods,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("Array.ForEach(data,null);")]
    [InlineData("Predicate<int> match=static x=>true;Array.ForEach(data,match);")]
    [InlineData("Action<int,int> action=static (x,y)=>{};Array.ForEach(data,action);")]
    [InlineData("int key=7;Array.ForEach(data,x=>{int item=key+x;});")]
    [InlineData("Array.ForEach(data,static x=>true);")]
    [InlineData("Array.ForEach(data,match:static x=>{});")]
    [InlineData("Array.ForEach(ref data,static x=>{});")]
    [InlineData("int result=Array.ForEach(data,static x=>{});")]
    public void Invalid_actions_shapes_and_void_value_use_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] data={7};"+body+"return 0;")).Success);

    [Fact]
    public void Forged_runtime_paths_do_not_grant_copy_input_proofs()
    {
        var source="namespace System{static class Array{public static void ForEach<T>(T[] array,Action<T> action){action(array[0]);}}}static class Program{static int Main()=>7;}";
        var compilation=Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp",source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3014");
    }

    [Theory] [InlineData("0,int.MinValue","DivideByZeroException","除数为零")] [InlineData("int.MinValue,0","OverflowException","溢出")]
    public void Actions_execute_in_original_array_order(string values,string exception,string message)
    {
        var source=Source("int[] data={"+values+"};Array.ForEach(data,Visit);return 0;","static void Visit(int x){if(x==0){int fail=1/x;}else{int fail=checked(-x);}}");
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception,((error as TargetInvocationException)?.InnerException??error).GetType().Name);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains(message,Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_callbacks_copy_snapshots_and_zero_size_effects(bool panic)
    {
        var source=panic
            ? Source("Unit[] data=new Unit[3];Array.ForEach(data,static x=>{int zero=0;int fail=1/zero;});return 7;",types:"struct Unit{}")
            : Source("""
                int[] data={1,3,7};int trace=0;Array.ForEach(action:Build(ref trace),array:Once(ref data,ref trace));if(trace!=21)return 1;
                Row[] rows={new(){Key=7,A=11,B=13,C=17,D=19}};Array.ForEach(rows,static x=>{x.Key=99;int check=19/(int)x.D;});if(rows[0].Key!=7)return 2;
                Func<int>[] functions={static()=>1,static()=>7};Array.ForEach(functions,static read=>{int check=7/read();});
                double[] numbers={1.0,7.5};Array.ForEach(numbers,static x=>{Leaf probe=new(){Key=(int)x};});
                Action<int> action=Good;Array.ForEach(action:action,array:Change(ref data,ref action));
                short[] small={1,7};Each(in small,static x=>{int check=7/x;});
                int[] empty=Array.Empty<int>();Array.ForEach(empty,static x=>{int fail=1/x;});
                data[0]=99;return data[0]==99&&small[1]==7?7:9;
                ""","static Action<int> Build(ref int trace){trace=trace*10+2;return Good;}static ref int[] Once(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static void Good(int x){Leaf probe=new(){Key=x};}static void Bad(int x){int zero=0;int fail=1/zero;}static ref int[] Change(ref int[] data,ref Action<int> action){action=Bad;return ref data;}static void Each<T>(in T[] data,Action<T> action)where T:unmanaged=>Array.ForEach(data,action);",
                "struct Row{public long Key,A,B,C,D;}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        if(!panic)Assert.Equal(7,compilation.InterpretWithResources().ExitCode);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"array-for-each.exe"),optimize:true);
        Assert.Equal(panic?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
