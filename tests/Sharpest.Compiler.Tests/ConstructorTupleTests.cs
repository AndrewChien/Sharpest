using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorTupleTests
{
    private static string Source(string types,string body,string methods="") => "using System;class Leaf{public int Value;}"+
        types+"static class Program{static int Mark(ref int trace,int n){trace=trace*10+n;return n;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name,string types,string body,int allocations=0,string methods="") => [name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("scalar_types", "struct S{public int Value;public S((int a,int b) input){Value=input.a+input.b;}public S((bool a,bool b) input){Value=0;}}", "S a=new((3,4));return a.Value;");
        yield return Case("int_identity", "struct S{public int Value;public S((byte a,int b) input){Value=3;}public S((int a,int b) input){Value=7;}}", "S a=new((1,2));return a.Value;");
        yield return Case("byte_identity", "struct S{public int Value;public S((byte a,int b) input){Value=7;}public S((int a,int b) input){Value=3;}}", "byte n=1;S a=new((n,2));return a.Value;");
        yield return Case("constant_narrowing", "struct S{public int Value;public S((byte a,bool b) input){Value=input.a;}public S((bool a,int b) input){Value=0;}}", "const int n=7;S a=new((n,true));return a.Value;");
        yield return Case("different_arity", "struct S{public int Value;public S((int a,int b) input){Value=input.a+input.b;}public S((int a,int b,int c) input){Value=0;}}", "S a=new((3,4));return a.Value;");
        yield return Case("nested_tuple", "struct S{public int Value;public S(((int a,int b) row,bool take) input){Value=input.take?input.row.a+input.row.b:0;}public S(((byte a,int b) row,bool take) input){Value=0;}}", "S a=new(((3,4),true));return a.Value;");
        yield return Case("null_element", "struct S{public int Value;public S((int? a,int b) input){Value=input.a.HasValue?0:input.b;}public S((bool a,bool b) input){Value=0;}}", "S a=new((null,7));return a.Value;");
        yield return Case("default_element", "struct S{public int Value;public S((int? a,int b) input){Value=input.a.HasValue?0:input.b;}public S((bool a,bool b) input){Value=0;}}", "S a=new((default,7));return a.Value;");
        yield return Case("enum_zero", "enum E{Zero}struct S{public int Value;public S((E a,int b) input){Value=input.a==E.Zero?input.b:0;}public S((bool a,bool b) input){Value=0;}}", "S a=new((0,7));return a.Value;");
        yield return Case("owned_target_new", "struct S{public Leaf Item;public S((Leaf item,int tag) input){Item=input.item;}public S((int item,bool tag) input){Item=new();}}", "S a=new((new(){Value=7},1));return a.Item.Value;",1);
        yield return Case("owned_explicit_new", "struct S{public Leaf Item;public S((Leaf item,int tag) input){Item=input.item;}public S((int item,bool tag) input){Item=new();}}", "S a=new((new Leaf(){Value=7},1));return a.Item.Value;",1);
        yield return Case("owned_variable", "struct S{public Leaf Item;public S((Leaf item,int tag) input){Item=input.item;}public S((int item,bool tag) input){Item=new();}}", "Leaf item=new(){Value=7};S a=new((item,1));return a.Item.Value;",1);
        yield return Case("source_order", "struct S{public int Value;public S((int a,int b) input,int tag){Value=input.a*100+input.b*10+tag;}public S((bool a,bool b) input,int tag){Value=0;}}", "int trace=0;S a=new(input:(Mark(ref trace,1),Mark(ref trace,2)),tag:Mark(ref trace,3));return trace==123&&a.Value==123?7:0;");
        yield return Case("nested_source_order", "struct S{public int Value;public S(((int a,int b) row,int c) input){Value=input.row.a*100+input.row.b*10+input.c;}public S(((byte a,int b) row,int c) input){Value=0;}}", "int trace=0;S a=new(((Mark(ref trace,1),Mark(ref trace,2)),Mark(ref trace,3)));return trace==123&&a.Value==123?7:0;");
        yield return Case("output_leaf", "struct S{public Leaf Item;public S((Leaf item,int tag) input){Item=input.item;}public S((int item,bool tag) input){Item=new();}}", "S a=new((Make(out var n),1));return a.Item.Value+n;",1,methods:"static Leaf Make(out int n){n=4;return new(){Value=3};}");
        yield return Case("collection_leaf", "struct S{public int Value;public S((int[] values,int tag) input){Value=input.values[0]+input.values[1];}public S((bool values,bool tag) input){Value=0;}}", "S a=new(([3,4],1));return a.Value;",1);
        yield return Case("lambda_leaf", "struct S{public int Value;public S((Func<int,int> map,int n) input){Value=input.map(input.n);}public S((int map,bool n) input){Value=0;}}", "S a=new((static n=>n+3,4));return a.Value;");
        yield return Case("lambda_arity_leaf", "struct S{public int Value;public S((Func<int> map,int n) input){Value=input.map()+input.n;}public S((Func<int,int> map,int n) input){Value=0;}}", "S a=new((static ()=>3,4));return a.Value;");
        yield return Case("lambda_result_leaf", "struct S{public int Value;public S((Func<int> map,int n) input){Value=input.map();}public S((Func<bool> map,int n) input){Value=0;}}", "S a=new((static ()=>7,1));return a.Value;");
        yield return Case("method_group_leaf", "struct S{public int Value;public S((Func<int,int> map,int n) input){Value=input.map(input.n);}public S((int map,bool n) input){Value=0;}}", "S a=new((Seven,4));return a.Value;",methods:"static int Seven(int n)=>n+3;");
        yield return Case("conditional_new_leaf", "struct S{public Leaf Item;public S((Leaf item,int n) input){Item=input.item;}public S((int item,bool n) input){Item=new();}}", "bool take=true;S a=new((take?new(){Value=7}:new(){Value=3},1));return a.Item.Value;",1);
        yield return Case("nullable_tuple_target", "struct S{public int Value;public S((int a,int b) input){Value=7;}public S((int a,int b)? input){Value=3;}}", "S a=new((3,4));return a.Value;");
        yield return Case("nullable_element_target", "struct S{public int Value;public S((byte? a,int b) input){Value=7;}public S((int? a,int b) input){Value=3;}}", "S a=new((null,1));return a.Value;");
        yield return Case("parentheses_and_names", "struct S{public int Value;public S((byte a,int b) input){Value=3;}public S((int x,int y) input){Value=input.x+input.y;}}", "S a=new((((x:3,y:4))));return a.Value;");
        yield return Case("generic_forward", "struct S<T> where T:unmanaged{public T Item;public int Tag;public S((T item,int tag) input){Item=input.item;Tag=input.tag;}public S((T item,bool tag) input){Item=input.item;Tag=0;}}", "S<int> a=Make(3);return a.Item+a.Tag;",methods:"static S<T> Make<T>(T input) where T:unmanaged=>new((input,4));");
        yield return Case("generic_selection", "struct S<T>{public int Value;public S((T item,int tag) input){Value=3;}public S((int item,int tag) input){Value=7;}}", "S<int> direct=new((1,0));S<int> forward=Make(1);return direct.Value==7&&forward.Value==3?7:0;",methods:"static S<T> Make<T>(T input)=>new((input,0));");
        yield return Case("owned_nested", "class C{public Leaf Item;public C(((Leaf item,int n) row,int tag) input){Item=input.row.item;}public C(((int item,bool n) row,int tag) input){Item=new();}}", "C a=new(((new(){Value=7},1),2));return a.Item.Value;",2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Tuple_constructor_values_match_csharp_and_resources(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row=>(string)row[0] is "source_order" or "owned_nested" or "output_leaf" or "lambda_leaf" or "generic_selection")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_tuple_arguments_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("struct S{public S((byte a,int b) input){}public S((int a,byte b) input){}}","S a=new((1,1));return 0;","SHP3060")]
    [InlineData("struct S{public S((byte a,bool b) input){}public S((bool a,int b) input){}}","S a=new((256,true));return 0;","SHP1004")]
    [InlineData("struct S{public S((int a,int b,int c) input){}public S(bool input){}}","S a=new((1,2));return 0;","SHP1004")]
    [InlineData("struct S{public S((Func<int> map,int n) input){}public S((Func<bool> map,int n) input){}}","S a=new((static ()=>{while(true){}},1));return 0;","SHP3060")]
    [InlineData("struct S{public S((Leaf item,int tag) input){}public S((int item,bool tag) input){}}","Leaf item=new();S a=new((item,1));return item.Value;","OWN2001")]
    [InlineData("struct S{public S((Leaf a,Leaf b) input){}public S((int a,bool b) input){}}","Leaf item=new();S a=new((item,item));return 0;","OWN2001")]
    [InlineData("struct S{public S((int a,int b) input){}public S((bool a,bool b) input){}}","int n;S a=new((n,1));return 0;","SHP2001")]
    [InlineData("struct S{public S((ReadOnlySpan<int> a,int b) input){}public S((bool a,bool b) input){}}","return 0;","SHP3052")]
    [InlineData("struct S{public S((int a,int b)? input){}public S((bool a,bool b)? input){}}","S a=new((null,1));return 0;","SHP1004")]
    [InlineData("struct S{public S((int a,int b) input){}public S((bool a,bool b) input){}}","S a=new(((1,2),3));return 0;","SHP1004")]
    public void Invalid_tuple_conversions_moves_and_ambiguities_are_rejected(string types,string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
