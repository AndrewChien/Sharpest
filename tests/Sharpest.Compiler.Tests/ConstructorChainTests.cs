using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorChainTests
{
    private static string Source(string types, string body, string methods = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{" + methods + "public static int Main(){" + body + "}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "") =>
        [name, Source(types, body, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("class_chain", "class C{public int Value;public C():this(4){Value+=3;}public C(int n){Value=n;}}", "C c=new();return c.Value;", 1);
        yield return Case("struct_chain", "struct C{public int Value;public C():this(4){Value+=3;}public C(int n){Value=n;}}", "C c=new();return c.Value;");
        yield return Case("struct_implicit_default", "struct C{public int Value;public C(int n):this(){Value+=n;}}", "C c=new(7);return c.Value;");
        yield return Case("struct_default_initializer", "struct C{public int Value=3;public C(int n):this(){Value+=n;}}", "C c=new(4);return c.Value;");
        yield return Case("struct_explicit_default", "struct C{public int Value=1;public C(){Value+=2;}public C(int n):this(){Value+=n;}}", "C c=new(4);return c.Value;");
        yield return Case("class_initializer_once", "class C{public int Value=1;public C():this(3){Value+=3;}public C(int n){Value+=n;}}", "C c=new();return c.Value;", 1);
        yield return Case("struct_initializer_once", "struct C{public int Value=1;public C():this(3){Value+=3;}public C(int n){Value+=n;}}", "C c=new();return c.Value;");
        yield return Case("private_target", "class C{public int Value;public C():this(7){}private C(int n){Value=n;}}", "C c=new();return c.Value;", 1);
        yield return Case("readonly_property", "readonly struct C{public int Value{get;}public C():this(4){Value+=3;}public C(int n){Value=n;}}", "C c=new();return c.Value;");
        yield return Case("init_property", "class C{public int Value{get;init;}public C():this(3){Value+=1;}public C(int n){Value=n;}}", "C c=new(){Value=7};return c.Value;", 1);
        yield return Case("expression_body", "struct C{public int Value;public C():this(4)=>Value+=3;public C(int n)=>Value=n;}", "C c=new();return c.Value;");
        yield return Case("early_return", "class C{public int Value;public C(bool take):this(7){if(take)return;Value=0;}public C(int n){Value=n;}}", "C c=new(true);return c.Value;", 1);
        yield return Case("three_levels", "class C{public int Value;public C():this(true){Value+=1;}public C(bool take):this(3){Value+=3;}public C(int n){Value=n;}}", "C c=new();return c.Value;", 1);
        yield return Case("instance_after_chain", "class C{public int Value;public C():this(4){int add=Add();Value+=add;}public C(int n){Value=n;}int Add()=>3;}", "C c=new();return c.Value;", 1);
        yield return Case("named_order", "struct C{public int Value;public C(ref int trace):this(right:Mark(ref trace,2),left:Mark(ref trace,1)){trace=trace*10+3;}private C(int left,int right){Value=left+right;}static int Mark(ref int trace,int n){trace=trace*10+n;return n;}}", "int trace=0;C c=new(ref trace);return trace==213&&c.Value==3?7:0;");
        yield return Case("optional_target", "class C{public int Value;public C(bool flag):this(value:3){}private C(int value,int extra=4){Value=value+extra;}}", "C c=new(true);return c.Value;", 1);
        yield return Case("out_forward", "struct C{public int Value;public C(ref int n,out int old):this(ref n,out old,3){Value++;}private C(ref int n,out int old,int add){old=n;n+=add;Value=n;}}", "int n=1;C c=new(ref n,out var old);return c.Value==5&&old==1&&n==4?7:0;");
        yield return Case("in_forward", "struct C{public int Value;public C(in Leaf item):this(in item,3){}private C(in Leaf item,int add){Value=item.Value+add;}}", "Leaf item=new(){Value=4};C c=new(in item);return c.Value+item.Value-4;", 1);
        yield return Case("out_local", "struct C{public int Value;public C():this(Seed(out int extra)){Value+=extra;}private C(int n){Value=n;}static int Seed(out int extra){extra=4;return 3;}}", "C c=new();return c.Value;");
        yield return Case("owned_parameter", "struct C{public Leaf Item;public C(Leaf item,bool tag):this(item){}public C(Leaf item){Item=item;}}", "Leaf item=new(){Value=7};C c=new(item,true);return c.Item.Value;", 1);
        yield return Case("owned_overwrite", "class C{public Leaf Item=new(){Value=1};public C():this(3){Item=new(){Value=7};}public C(int n){Item.Value+=n;}}", "C c=new();return c.Item.Value;", 3);
        yield return Case("owned_chain_initializer_once", "class C{public Leaf Item=new(){Value=1};public C():this(3){Item.Value+=3;}public C(int n){Item.Value+=n;}}", "C c=new();return c.Item.Value;", 2);
        yield return Case("owned_struct_initializer_once", "struct C{public Leaf Item=new(){Value=1};public C():this(3){Item.Value+=3;}public C(int n){Item.Value+=n;}}", "C c=new();return c.Item.Value;", 1);
        yield return Case("generic_owned", "class C<T>{public T Item;public C(T item):this(item,0){}private C(T item,int tag){Item=item;}}", "C<Leaf> c=new(new(){Value=7});return c.Item.Value;", 2);
        yield return Case("generic_selection", "struct C<T>{public int Value;public C(T item,bool tag):this(item){}public C(T item){Value=3;}public C(int item){Value=7;}}", "C<int> forwarded=new(1,true);C<int> direct=new(1);return forwarded.Value==3&&direct.Value==7?7:0;");
        yield return Case("tuple_target", "struct C{public int Value;public C():this((3,4)){}public C((int a,int b) input){Value=input.a+input.b;}public C((bool a,bool b) input){Value=0;}}", "C c=new();return c.Value;");
        yield return Case("lambda_target", "struct C{public int Value;public C():this(static n=>n+3,4){}private C(Func<int,int> map,int n){Value=map(n);}}", "C c=new();return c.Value;");
        yield return Case("borrow_forward", "readonly ref struct C{public readonly ReadOnlySpan<int> Items;public C(ReadOnlySpan<int> input):this(input,0){}private C(ReadOnlySpan<int> input,int tag){Items=input;}}", "int[] values=[7];C c=new(values);return c.Items[0];", 1);
        yield return Case("generic_borrow_forward", "readonly ref struct C<T>where T:unmanaged{public readonly ReadOnlySpan<T> Items;public C(in T[] input):this(input,0){}private C(ReadOnlySpan<T> input,int tag){Items=input;}}", "int[] values=[7];C<int> c=new(in values);return c.Items[0];", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Chained_values_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "named_order" or "owned_overwrite" or "owned_chain_initializer_once" or "generic_selection" or "borrow_forward")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_chains_preserve_order_and_resources(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Delegating_class_calls_the_target_without_another_allocation()
    {
        var compilation = FrontendTests.Compile(Source(
            "class C{public int Value=1;public C():this(3){Value+=3;}public C(int n){Value+=n;}}",
            "C c=new();return c.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var constructors = compilation.Lir!.Functions.Where(f => f.Symbol.Container == "C").ToArray();
        var outer = Assert.Single(constructors, f => f.Symbol.Name == "<new>");
        var target = Assert.Single(constructors, f => f.Symbol.Name == "<new:1>");
        Assert.Empty(outer.Blocks.SelectMany(b => b.Instructions).OfType<LirAllocate>());
        Assert.Single(outer.Blocks.SelectMany(b => b.Instructions).OfType<LirCall>(), call => call.Function == target.Symbol);
        Assert.Single(constructors.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirAllocate>());
    }

    [Theory]
    [InlineData("class C{public C():this() {}}", "return 0;", "SHP3061")]
    [InlineData("struct C{public C(int n):this(n){}}", "return 0;", "SHP3061")]
    [InlineData("class C{public C():this(0){}public C(int n):this(){}}", "return 0;", "SHP3061")]
    [InlineData("class C{public C():this(0){}public C(int n):this(true){}public C(bool n):this(){}}", "return 0;", "SHP3061")]
    [InlineData("struct C<T>{public C(T value):this(value,0){}public C(T value,int tag):this(value){}}", "return 0;", "SHP3061")]
    [InlineData("class C{public C():this(true){}public C(int n){}}", "return 0;", "SHP1004")]
    [InlineData("class C{public C():this(default){}public C(int n){}public C(bool n){}}", "return 0;", "SHP3060")]
    [InlineData("class C{public int Value;public C():this(this.Value){}public C(int n){}}", "return 0;", "SHP1002")]
    [InlineData("class C{public int Value;public C():this(Value){}public C(int n){}}", "return 0;", "SHP1002")]
    [InlineData("struct C{public Leaf Item;public C(Leaf item,bool tag):this(item){int n=item.Value;}public C(Leaf item){Item=item;}}", "return 0;", "OWN2001")]
    [InlineData("struct C{public Leaf Item;public C(bool tag):this(0){}public C(int n){}}", "return 0;", "SHP2001")]
    [InlineData("class C{public Leaf Item;public C(bool tag):this(0){}public C(int n){}}", "return 0;", "SHP2001")]
    [InlineData("class C{public C(out int n):this(){}public C(){}}", "return 0;", "SHP2001")]
    [InlineData("class C{public C():base(){}}", "return 0;", "SHP0002")]
    [InlineData("readonly ref struct C{public readonly ReadOnlySpan<int> Items;public C(ReadOnlySpan<int> input):this(new int[]{7},0){}private C(ReadOnlySpan<int> input,int tag){Items=input;}}", "return 0;", "SHP3010")]
    [InlineData("readonly ref struct C{public readonly ReadOnlySpan<int> Items;public C(in int[] input):this(input,0){}private C(ReadOnlySpan<int> input,int tag){Items=input;}}", "int[] input=[7];C c=new(in input);input=[9];return c.Items[0];", "OWN2002")]
    public void Invalid_cycles_instance_access_and_lifetimes_are_rejected(string types, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
