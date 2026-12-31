using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UserIncrementTests
{
    private const string Number = "struct N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};public static N operator --(N value)=>new(){Value=value.Value-1};}";
    private static string Source(string types, string methods, string body) =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}"+types+"static class Program{public static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name, string types, string body, string methods = "", int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("prefix", Number, "N value=new(){Value=6};N result=++value;return value.Value==7?result.Value:0;");
        yield return Case("postfix", Number, "N value=new(){Value=7};N result=value++;return value.Value==8?result.Value:0;");
        yield return Case("prefix_decrement", Number, "N value=new(){Value=8};return (--value).Value;");
        yield return Case("postfix_decrement", Number, "N value=new(){Value=7};N result=value--;return value.Value==6?result.Value:0;");
        yield return Case("copy_snapshot", Number, "N value=new(){Value=7};N old=value++;value.Value=99;return old.Value;");
        yield return Case("copy_in", "struct N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};N old=value++;return old.Value+value.Value;");
        yield return Case("struct_field", Number+"struct Box{public N Value;}", "Box box=new(){Value=new(){Value=6}};++box.Value;return box.Value.Value;");
        yield return Case("class_field", Number+"class Box{public N Value;}", "Box box=new(){Value=new(){Value=6}};box.Value++;return box.Value.Value;", allocations: 1);
        yield return Case("property", Number+"class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=7}};N old=box.Value++;return box.Value.Value==8?old.Value:0;", allocations: 1);
        yield return Case("array_once", Number, "int calls=0;N[] values={new(){Value=6}};++values[Index(ref calls)];return calls==1?values[0].Value:0;", "static int Index(ref int calls){calls++;return 0;}", 1);
        yield return Case("array_post_once", Number, "int calls=0;N[] values={new(){Value=7}};N old=values[Index(ref calls)]++;return calls==1?old.Value:0;", "static int Index(ref int calls){calls++;return 0;}", 1);
        yield return Case("list", Number, "List<N> values=new(1);values.Add(new(){Value=6});values[0]++;return values[0].Value;", allocations: 1);
        yield return Case("span", Number, "N[] values={new(){Value=6}};Span<N> view=values;view[0]++;return values[0].Value;", allocations: 1);
        yield return Case("ref_alias", Number, "N value=new(){Value=6};ref N alias=ref value;alias++;return value.Value;");
        yield return Case("ref_return_once", Number, "int calls=0;N value=new(){Value=6};Get(ref value,ref calls)++;return calls==1?value.Value:0;", "static ref N Get(ref N value,ref int calls){calls++;return ref value;}");
        yield return Case("ref_parameter", Number, "N value=new(){Value=3};N old=Next(ref value);return old.Value+value.Value;", "static N Next(ref N value)=>value++;");
        yield return Case("nullable_prefix", Number, "N? value=new N(){Value=6};N? result=++value;return value.Value.Value==7?result.Value.Value:0;");
        yield return Case("nullable_postfix", Number, "N? value=new N(){Value=7};N? result=value++;return value.Value.Value==8?result.Value.Value:0;");
        yield return Case("nullable_empty", Number, "N? value=null;N? before=value++;N? after=--value;return !value.HasValue&&!before.HasValue&&!after.HasValue?7:0;");
        yield return Case("nullable_declared", "struct N{public int Value;public static N? operator ++(N? value)=>new N(){Value=7};}", "N? value=null;N? old=value++;return !old.HasValue?value.Value.Value:0;");
        yield return Case("nullable_ordinary_priority", "struct N{public int Value;public static N operator ++(N value)=>new(){Value=0};public static N? operator ++(N? value)=>new N(){Value=7};}", "N? value=new N();++value;return value.Value.Value;");
        yield return Case("readonly_record", "readonly record struct N(int Value){public static N operator ++(N value)=>new(value.Value+1);}", "N value=new(6);++value;return value.Value;");
        yield return Case("generic_owner", "struct N<T>{public T Value;public static N<T> operator ++(N<T> value)=>value;}", "N<int> value=new(){Value=7};Next(ref value);return value.Value;", "static void Next<V>(ref N<V> value){value++;}");
        yield return Case("generic_copy_postfix", "struct N<T>where T:unmanaged{public T Value;public static N<T> operator ++(N<T> value)=>value;}", "N<int> value=new(){Value=7};return Next(ref value).Value;", "static N<V> Next<V>(ref N<V> value)where V:unmanaged=>value++;");
        yield return Case("interface", "interface I<T>where T:I<T>{static abstract T operator ++(T value);}struct N:I<N>{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};Next(ref value);return value.Value;", "static void Next<T>(ref T value)where T:I<T>{value++;}");
        yield return Case("interface_copy_postfix", "interface I<T>where T:I<T>{static abstract T operator ++(T value);}struct N:I<N>{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};N old=Next(ref value);return old.Value+value.Value;", "static T Next<T>(ref T value)where T:unmanaged,I<T> =>value++;");
        yield return Case("interface_nullable", "interface I<T>where T:struct,I<T>{static abstract T operator ++(T value);}struct N:I<N>{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N? value=new N(){Value=6};Next(ref value);return value.Value.Value;", "static void Next<T>(ref T? value)where T:struct,I<T>{value++;}");
        yield return Case("owned_prefix_statement", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};++value;return value.Value;", allocations: 2);
        yield return Case("owned_post_statement", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};value++;return value.Value;", allocations: 2);
        yield return Case("owned_prefix_result", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};N result=++value;return result.Value;", allocations: 2);
        yield return Case("owned_prefix_read", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};int result=Read(++value);return value.Value==7?result:0;", "static int Read(in N value)=>value.Value;", 2);
        yield return Case("owned_post_in", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};N old=value++;return old.Value+value.Value;", allocations: 2);
        yield return Case("owned_post_in_read", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};int old=Read(value++);return old+value.Value;", "static int Read(in N value)=>value.Value;", 2);
        yield return Case("owned_post_in_struct", "struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N value=new(){Value=new(){Value=3}};N old=value++;return old.Value.Value+value.Value.Value;", allocations: 2);
        yield return Case("owned_post_in_property", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};N old=box.Value++;return old.Value+box.Value.Value;", allocations: 3);
        yield return Case("owned_array_statement", "struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N[] values={new(){Value=new(){Value=6}}};values[0]++;return values[0].Value.Value;", allocations: 3);
        yield return Case("nullable_owned_statement", "struct N{public Leaf Value;public static N operator ++(N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N? value=new N(){Value=new(){Value=6}};value++;N result=(N)value;return result.Value.Value;", allocations: 2);
        yield return Case("nullable_owned_post_in", "struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N? value=new N(){Value=new(){Value=3}};N? before=value++;N old=(N)before;N current=(N)value;return old.Value.Value+current.Value.Value;", allocations: 2);
        yield return Case("owned_loop", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};for(int i=0;i<4;i++,value++){}return value.Value;", allocations: 5);
        yield return Case("local_void", "class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};static void Next(ref N input)=>input++;Next(ref value);return value.Value;", allocations: 2);
        yield return Case("identity_post_statement", "class N{public int Value;public static N operator ++(N value){value.Value++;return value;}}", "N value=new(){Value=6};value++;return value.Value;", allocations: 1);
        yield return Case("identity_prefix_result", "class N{public int Value;public static N operator ++(N value){value.Value++;return value;}}", "N value=new(){Value=6};N result=++value;return result.Value;", allocations: 1);
        yield return Case("owned_decrement", "class N{public int Value;public static N operator --(in N value)=>new(){Value=value.Value-1};}", "N value=new(){Value=4};N old=value--;return old.Value+value.Value;", allocations: 2);
        yield return Case("owned_post_field", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}class Box{public N Value;}", "Box box=new(){Value=new(){Value=3}};N old=box.Value++;return old.Value+box.Value.Value;", allocations: 3);
        yield return Case("owned_post_discarded_statement", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};value++;return value.Value;", allocations: 2);
        yield return Case("owned_post_discard", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};Ignore(value++);return value.Value;", "static void Ignore(N value){}", 2);
        yield return Case("interface_in_owned", "interface I<T>where T:I<T>{static abstract T operator ++(in T value);}class N:I<N>{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};N old=Next(ref value);return old.Value+value.Value;", "static T Next<T>(ref T value)where T:I<T> =>value++;", 2);
        yield return Case("interface_in_owned_prefix", "interface I<T>where T:I<T>{static abstract T operator ++(in T value);}class N:I<N>{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=6};N result=Next(value);return result.Value;", "static T Next<T>(T value)where T:I<T> =>++value;", 2);
        yield return Case("interface_nullable_copy_postfix", "interface I<T>where T:struct,I<T>{static abstract T operator ++(T value);}struct N:I<N>{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}", "N? value=new N(){Value=3};N? old=Next(ref value);return old.Value.Value+value.Value.Value;", "static T? Next<T>(ref T? value)where T:unmanaged,I<T> =>value++;");
        yield return Case("interface_nullable_in_owned", "interface I<T>where T:struct,I<T>{static abstract T operator ++(in T value);}struct N:I<N>{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N? value=new N(){Value=new(){Value=3}};N? oldValue=Next(ref value);N old=(N)oldValue;N current=(N)value;return old.Value.Value+current.Value.Value;", "static T? Next<T>(ref T? value)where T:struct,I<T> =>value++;", 2);
        yield return Case("nullable_declared_owned", "struct N{public Leaf Value;public static N? operator ++(in N? value)=>new N(){Value=new(){Value=4}};}", "N? value=new N(){Value=new(){Value=3}};N? before=value++;N old=(N)before;N current=(N)value;return old.Value.Value+current.Value.Value;", allocations: 2);
        yield return Case("loop_post_in_result", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};int sum=0;for(int i=0;i<2;i++){N old=value++;sum+=old.Value;}return sum;", allocations: 3);
        yield return Case("branch_post_in_result", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};bool yes=true;N old=yes?value++:value++;return old.Value+value.Value;", allocations: 2);
        yield return Case("prefix_post_mix", Number, "N value=new(){Value=2};int sum=Read(value++,++value);return sum;", "static int Read(N a,N b)=>a.Value+b.Value+1;");
        yield return Case("old_temporary_read", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}", "N value=new(){Value=3};int old=value++.Value;return old+value.Value;", allocations: 2);
        yield return Case("nullable_array_borrowed", "struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=value.Value.Value+1}};}", "N?[] values={new N(){Value=new(){Value=6}}};values[0]++;return values[0]?.Value.Value??0;", allocations: 3);
        yield return Case("postfix_old_mutable", "class N{public int Value;public static N operator ++(in N value)=>new(){Value=value.Value+1};}class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};N old=box.Value++;old.Value=3;return box.Value.Value+old.Value;", allocations: 3);
        yield return Case("postfix_old_view", "class N{public int[] Values;public static N operator ++(in N value)=>new(){Values=new[]{4}};}", "N value=new(){Values=new[]{3}};N oldValue=value++;int old=View(oldValue)[0];return old+value.Values[0];", "static ReadOnlySpan<int> View(in N value)=>value.Values;", 4);
        yield return Case("generic_nullable_ordinary", "struct N<T>{public int Value;public static N<T> operator ++(N<T> value)=>new(){Value=0};public static N<T>? operator ++(N<T>? value)=>new N<T>(){Value=7};}", "N<int>? value=null;Next(ref value);return value.Value.Value;", "static void Next<V>(ref N<V>? value){value++;}");
        yield return Case("interface_nullable_declared", "interface I<T>where T:struct,I<T>{static abstract T? operator ++(T? value);}struct N:I<N>{public int Value;public static N? operator ++(N? value)=>new N(){Value=7};}", "N? value=null;Next(ref value);return value.Value.Value;", "static void Next<T>(ref T? value)where T:struct,I<T>{value++;}");
        yield return Case("nullable_owned_empty", "struct N{public Leaf Value;public static N operator ++(N value)=>new(){Value=new(){Value=7}};}", "N? value=null;value++;return value.HasValue?0:7;");
        yield return Case("nullable_owned_empty_post_in", "struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new(){Value=7}};}", "N? value=null;N? old=value++;return old.HasValue||value.HasValue?0:7;");
        yield return Case("owned_generic_statement", "struct N<T>{public T Value;public static N<T> operator ++(N<T> value)=>value;}", "N<Leaf> value=new(){Value=new(){Value=7}};Next(ref value);return value.Value.Value;", "static void Next<V>(ref N<V> value){value++;}", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Increment_values_and_resources_match(string name, string source, int allocations)
    {
        _=name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("struct N{public static int operator ++(N value)=>7;}", "", "return 0;", "SHP3064")]
    [InlineData("struct N{public static N operator ++(int value)=>new();}", "", "return 0;", "SHP3064")]
    [InlineData("struct N{public static N operator ++(ref N value)=>value;}", "", "return 0;", "SHP3064")]
    [InlineData(Number,"","N value;value++;return 0;","SHP2001")]
    [InlineData(Number,"static void Bad(out N value){value++;}","return 0;","SHP2001")]
    [InlineData(Number,"static void Bad(in N value){value++;}","return 0;","SHP3006")]
    [InlineData(Number,"","N[] values={new()};ReadOnlySpan<N> view=values;view[0]++;return 0;","SHP3006")]
    [InlineData(Number+"class Box{public N Value{get;}}","","Box box=new();box.Value++;return 0;","SHP3004")]
    [InlineData("class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}","","N value=new();N old=value++;return old.Value;","OWN2001")]
    [InlineData("class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}","static int Read(in N value)=>value.Value;","N value=new();return Read(value++);","OWN2001")]
    [InlineData("class N{public int Value;public static N operator ++(N value)=>new(){Value=value.Value+1};}","","N value=new();N result=++value;return value.Value;","OWN2001")]
    [InlineData("struct N{public Leaf Value;public static N operator ++(N value)=>value;}","","N[] values={new(){Value=new()}};values[0]++;return 0;","SHP3014")]
    [InlineData("struct N{public Leaf Value;public static N operator ++(in N value)=>new(){Value=new()};}","","N[] values={new(){Value=new()}};N old=values[0]++;return 0;","SHP3014")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator ++(T value);}","static T Bad<T>(ref T value)where T:I<T> =>value++;","return 0;","OWN2001")]
    [InlineData(Number,"","N value=new();ref N alias=ref value++;return 0;","SHP3008")]
    [InlineData("class N{public int Value;public static N operator ++(N value)=>value;}","","N value=new();N old=value++;return old.Value;","OWN2001")]
    [InlineData("class N{public int Value;public static N operator ++(N value)=>new(){Value=7};}class Box{public N Value{get;set;}}","","Box box=new(){Value=new()};N old=box.Value++;return 0;","OWN2001")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator ++(T value);}","static T Bad<T>(ref T value)where T:I<T> =>++value;","return 0;","OWN2001")]
    [InlineData("struct N{public static N? operator ++(N value)=>null;}","","return 0;","SHP3064")]
    [InlineData("struct N{public static N operator ++(N? value)=>new();}","","return 0;","SHP3064")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator ++(T value);}","","return 0;","SHP3064")]
    [InlineData("class N{public int[] Values;public static N operator ++(in N value)=>new(){Values=new[]{4}};}class Box{public N Value{get;set;}}","static ReadOnlySpan<int> View(in N value)=>value.Values;static ReadOnlySpan<int> Bad(ref Box box)=>View(box.Value++);","return 0;","SHP3010")]
    [InlineData("class N{public int Value;public static N operator ++(in N value)=>new(){Value=7};}class Box{public N Value{get;set;}}","","Box box=new(){Value=new()};N result=++box.Value;return 0;","OWN2003")]
    [InlineData("struct N{public Leaf Value;public static N operator ++(N value)=>value;}","","N? value=null;N? old=value++;return 0;","OWN2001")]
    [InlineData("class N{public int[] Values;public static N operator ++(in N value)=>new(){Values=new[]{4}};}","static ReadOnlySpan<int> View(in N value)=>value.Values;","N value=new(){Values=new[]{3}};return View(value++)[0];","SHP3010")]
    public void Invalid_increment_declarations_and_resources_are_rejected(string types,string methods,string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,methods,body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "ref_return_once" or "owned_post_statement" or "owned_post_in" or "nullable_owned_post_in" or "interface_in_owned" or "postfix_old_view")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [Fact]
    public void Prefix_and_postfix_share_the_operator_implementation()
    {
        var compilation=FrontendTests.Compile(Source(Number,"","N value=new(){Value=2};N old=value++;N current=++value;return old.Value+current.Value+1;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var target=Assert.Single(compilation.Lir!.Functions, function=>function.Symbol.Container=="N" && function.Symbol.SourceName.Contains("PlusPlusToken"));
        Assert.Equal(2,compilation.Lir.Functions.SelectMany(function=>function.Blocks).SelectMany(block=>block.Instructions)
            .OfType<LirCall>().Count(call=>ReferenceEquals(call.Function,target.Symbol)));
        Assert.Equal(7,compilation.Interpret());
        compilation.EmitLlvm();
    }

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_increments(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
