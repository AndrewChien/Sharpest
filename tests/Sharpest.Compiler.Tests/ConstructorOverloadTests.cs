using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorOverloadTests
{
    private static string Source(string types,string body,string methods="") =>
        "using System;class Leaf{public int Value;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int n){trace=trace*10+n;return n;}"+methods+"public static int Main(){"+body+"}}";

    private static object[] Case(string name,string types,string body,int allocations=0,string methods="") =>
        [name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("struct_arity",
            "struct S{public int Value;public S(){Value=1;}public S(int n){Value=n;}public S(int a,int b){Value=a+b;}}",
            "S a=new();S b=new(2);S c=new(1,3);return a.Value+b.Value+c.Value;");
        yield return Case("class_arity",
            "class C{public int Value;public C(){Value=3;}public C(int n){Value=n;}}",
            "C a=new();C b=new(4);return a.Value+b.Value;",2);
        yield return Case("class_zero_before_optional",
            "class C{public int Value;public C(int n=99){Value=n;}public C(){Value=7;}}",
            "C a=new();return a.Value;",1);
        yield return Case("struct_default_bypasses_optional",
            "struct S{public int Value;public S(int n=99){Value=n;}public S(int a,int b){Value=a+b;}}",
            "S a=new();S b=new(7);return a.Value+b.Value;");
        yield return Case("default_does_not_call_constructor",
            "struct S{public int Value;public S(){Value=7;}public S(int n){Value=n;}}",
            "S a=default;S b=new();return a.Value+b.Value;");
        yield return Case("named_types",
            "struct S{public int Value;public S(int number){Value=number;}public S(bool flag){Value=flag?1:0;}}",
            "S a=new(number:6);S b=new(flag:true);return a.Value+b.Value;");
        yield return Case("generic_collapsed_signatures",
            "struct S<T>{public int Value;public S(T item){Value=3;}public S(int code){Value=code;}}",
            "S<int> a=new(item:9);S<int> b=new(code:4);return a.Value+b.Value;");
        yield return Case("generic_defaults",
            "struct S<T> where T:unmanaged{public T Value;public int Tag;public S(T item){Value=item;Tag=0;}public S(T item,int tag=4){Value=item;Tag=tag;}}",
            "S<int> a=new(tag:4,item:3);return a.Value+a.Tag;");
        yield return Case("generic_forward",
            "struct S<T> where T:unmanaged{public T Value;public S(T item){Value=item;}public S(T item,int tag){Value=item;}}",
            "S<int> a=Make(7);return a.Value;",methods:"static S<T> Make<T>(T item) where T:unmanaged=>new(item,0);");
        yield return Case("value_and_ref",
            "struct S{public int Value;public S(int n){Value=n;}public S(ref int n){Value=n;n++;}}",
            "int n=3;S a=new(n);S b=new(ref n);return n==4?a.Value+b.Value+1:0;");
        yield return Case("explicit_in",
            "struct S{public int Value;public S(Leaf item){Value=item.Value;}public S(in Leaf item){Value=item.Value;}}",
            "Leaf item=new(){Value=7};S a=new(in item);return a.Value+item.Value-7;",1);
        yield return Case("owned_output",
            "struct S{public int Value;public S(int n){Value=n;}public S(out Leaf item){Value=3;item=new(){Value=4};}}",
            "S a=new(out var item);return a.Value+item.Value;",1);
        yield return Case("output_discard",
            "struct S{public int Value;public S(int n){Value=n;}public S(out Leaf item){Value=7;item=new(){Value=4};}}",
            "S a=new(out Leaf _);return a.Value;",1);
        yield return Case("named_source_order",
            "struct S{public int Value;public S(int n){Value=n;}public S(int a,int b,int c=3){Value=a*100+b*10+c;}}",
            "int trace=0;S a=new(b:Mark(ref trace,1),a:Mark(ref trace,2));return trace==12&&a.Value==213?7:0;");
        yield return Case("owned_target_new",
            "struct S{public Leaf Item;public S(){Item=new(){Value=3};}public S(Leaf item){Item=item;}}",
            "S a=new(new(){Value=7});return a.Item.Value;",1);
        yield return Case("owned_initializer_overwrite",
            "class C{public Leaf Item;public C(){Item=new(){Value=1};}public C(int n){Item=new(){Value=n};}}",
            "C a=new(3){Item=new(){Value=7}};return a.Item.Value;",3);
        yield return Case("declaration_initializer_order",
            "class C{public int Value=3;public C(){}public C(int n){Value+=n;}}",
            "C a=new(4);return a.Value;",1);
        yield return Case("private_factory",
            "class C{public int Value;private C(){Value=7;}public C(int n){Value=n;}public static C Make()=>new();}",
            "C a=C.Make();return a.Value;",1);
        yield return Case("target_lambda",
            "struct S{public int Value;public S(int n){Value=n;}public S(Func<int,int> map,int input){Value=map(input);}}",
            "S a=new(static n=>n+3,4);return a.Value;");
        yield return Case("borrowed_generic_second_overload",
            "readonly ref struct R<T> where T:unmanaged{public ReadOnlySpan<T> Data{get;}public R(ReadOnlySpan<T> data){Data=data;}public R(int tag,in T[] source){Data=source;}}",
            "int[] values={7};R<int> a=Read(in values);int n=a.Data[0];values[0]=9;return n;",1,
            "static R<T> Read<T>(in T[] source) where T:unmanaged=>new(0,in source);");
        yield return Case("generic_class_second_overload",
            "class C<T>{public T Value;public C(T item){Value=item;}public C(int tag,T item){Value=item;}}",
            "C<Leaf> a=new(0,new(){Value=7});return a.Value.Value;",2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Unique_constructor_shapes_match_csharp_and_resources(string name,string source,int allocations)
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
        .Where(row=>(string)row[0] is "class_arity" or "named_source_order" or "owned_output" or "borrowed_generic_second_overload" or "generic_class_second_overload")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_selected_constructors_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("struct S{public S(int n){}public S(int other){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S(int n){}public S(int other=7){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S(ref int n){}public S(out int n){n=0;}}","return 0;","SHP1003")]
    [InlineData("struct S<T>{public S(T n){}public S(T other){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S(in int n){}public S(ref int n){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S((int a,int b) n){}public S((int x,int y) n){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S((int a,int b)[] n){}public S((int x,int y)[] n){}}","return 0;","SHP1003")]
    [InlineData("struct Box<T>{}struct S{public S(Box<(int a,int b)> n){}public S(Box<(int x,int y)> n){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S(Func<(int a,int b),int> n){}public S(Func<(int x,int y),int> n){}}","return 0;","SHP1003")]
    [InlineData("struct S{public S(int n){}public S(bool n){}}","S a=new(7);return 0;","SHP3060")]
    [InlineData("struct S{public S(int n){}public S(int n,int extra=0){}}","S a=new(7);return 0;","SHP3060")]
    [InlineData("struct S{public S(int n){}public S(in int n){}}","int n=7;S a=new(n);return 0;","SHP3060")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","S a=new(1,2,3);return 0;","SHP1004")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","S a=new(unknown:1);return 0;","SHP1004")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","S a=new(a:1,a:2);return 0;","SHP1004")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","S a=new(b:1,2);return 0;","SHP1004")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","int n=1;S a=new(out n);return 0;","SHP1004")]
    [InlineData("class C{private C(){}public C(int n){}}","C a=new();return 0;","SHP1006")]
    [InlineData("class C{public C(int n){}public C(int a,int b){}}","C a=new();return 0;","SHP1004")]
    [InlineData("class C{public C(int n=1){}public C(bool flag=true){}}","C a=new();return 0;","SHP3060")]
    [InlineData("struct S{public S(int n){}public S(int a,int b){}}","S a=new(true,false);return 0;","SHP1004")]
    [InlineData("struct S{public S(){}public S(out int n){}}","return 0;","SHP2001")]
    [InlineData("struct S<T>{public T Item;public S(T item){Item=item;}public S(int tag){}}","return 0;","SHP2001")]
    [InlineData("struct S{public Leaf Item;public S(){Item=new();}public S(Leaf item){Item=item;}}","Leaf item=new();S a=new(item);return item.Value;","OWN2001")]
    [InlineData("readonly ref struct R<T> where T:unmanaged{public ReadOnlySpan<T> Data{get;}public R(ReadOnlySpan<T> data){Data=data;}public R(int tag,in T[] source){Data=source;}}","int[] values={7};R<int> a=new(0,in values);values[0]=9;return a.Data[0];","OWN2002")]
    [InlineData("readonly ref struct R<T> where T:unmanaged{public ReadOnlySpan<T> Data{get;}public R(ReadOnlySpan<T> data){Data=data;}public R(int tag,in T[] source){Data=source;}}","R<int> a=new(0,new[]{7});return a.Data[0];","SHP3010")]
    public void Invalid_signatures_calls_and_lifetimes_are_rejected(string types,string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
