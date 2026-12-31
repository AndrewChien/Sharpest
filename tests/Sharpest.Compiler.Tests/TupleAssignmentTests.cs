using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TupleAssignmentTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        class Box{public Leaf Child;public int Tag;}
        class Cell{public int Value{get;set;}}
        struct Pair{public int X;public int Y;}
        struct OwnedBuffer{public int[] Values;}
        static class Program{
            static Leaf Make(int value)=>new Leaf{Value=value};
            static Box MakeBox(int value)=>new Box{Child=Make(value),Tag=value};
            static (int First,int Second) Numbers()=>(3,4);
            static (Leaf Child,int Tag) Own()=>(Make(3),4);
            static int Next(ref int calls,int value){calls=calls*10+value;return value;}
            static ref int Ref(ref int value)=>ref value;
        """ + extra + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["swap", "int a=3;int b=4;(a,b)=(b,a);return a*10+b;", 43, 0];
        yield return ["same_target", "int a=0;(a,a)=(3,4);return a;", 4, 0];
        yield return ["uninitialized", "int a;int b;(a,b)=Numbers();return a+b;", 7, 0];
        yield return ["names", "int a=0;int b=0;(a,b)=(Right:3,Left:4);return a+b;", 7, 0];
        yield return ["tuple_source", "var source=(X:3,Y:4);int a=0;int b=0;(a,b)=source;return a+b;", 7, 0];
        yield return ["nested", "int a=0;int b=0;int c=0;((a,b),c)=((3,4),9);return a+b;", 7, 0];
        yield return ["long", "int a=0;int b=0;(a,_,_,_,_,_,_,b,_)=(3,1,2,3,4,5,6,4,8);return a+b;", 7, 0];
        yield return ["tuple_target", "(int A,int B) pair=default;int tag=0;(pair,tag)=((X:3,Y:4),7);return pair.A+pair.B;", 7, 0];
        yield return ["promote", "int a=0;int b=0;var source=((byte)3,(char)4);(a,b)=source;return a+b;", 7, 0];
        yield return ["constants", "byte a=0;char b='a';(a,b)=(3,(char)4);return a+b;", 7, 0];
        yield return ["nullable", "int? a=3;int b=0;(a,b)=(null,7);return (a??0)+b;", 7, 0];
        yield return ["result", "int a=0;int b=0;var result=((a,b)=(3,4));return result.Item1+result.Item2;", 7, 0];
        yield return ["result_snapshot", "int a=0;var result=((a,a)=(3,4));a=9;return result.Item1+result.Item2;", 7, 0];
        yield return ["result_conversion", "int a=0;int b=0;var source=((byte)3,(char)4);var result=((a,b)=source);return result.Item1+result.Item2;", 7, 0];
        yield return ["nested_result", "int a=0;int b=0;int c=0;var result=(((a,b),c)=((3,4),9));return result.Item1.Item1+result.Item1.Item2;", 7, 0];
        yield return ["chained", "int a=0;int b=0;int c=0;int d=0;(a,b)=((c,d)=(3,4));return a+b+c+d;", 14, 0];
        yield return ["discard", "int a=0;(a,_)=(7,4);return a;", 7, 0];
        yield return ["existing_underscore", "int _=9;(_,_)=(3,4);return _;", 4, 0];
        yield return ["all_discard", "(_,_)=(3,4);return 7;", 7, 0];
        yield return ["fields", "Pair p=default;(p.X,p.Y)=(3,4);return p.X+p.Y;", 7, 0];
        yield return ["class_fields", "Box b=MakeBox(1);int tag=0;(b.Tag,tag)=(3,4);return b.Tag+tag;", 7, 2];
        yield return ["properties", "Cell a=new();Cell b=new();(a.Value,b.Value)=(3,4);return a.Value+b.Value;", 7, 2];
        yield return ["array_swap", "int[] a={3,4};(a[0],a[1])=(a[1],a[0]);return a[0]*10+a[1];", 43, 1];
        yield return ["array_alias", "int[] a={0};(a[0],a[0])=(3,4);return a[0];", 4, 1];
        yield return ["list_swap", "List<int> a=new(2){3,4};(a[0],a[1])=(a[1],a[0]);return a[0]*10+a[1];", 43, 1];
        yield return ["span_swap", "int[] a={3,4};Span<int> s=a;(s[0],s[1])=(s[1],s[0]);return s[0]*10+s[1];", 43, 1];
        yield return ["array_inline", "Pair[] a={new Pair{X=1,Y=2}};(a[0].X,a[0].Y)=(3,4);return a[0].X+a[0].Y;", 7, 1];
        yield return ["order", "int calls=0;int[] a={0,0};(a[Next(ref calls,0)],a[Next(ref calls,1)])=(Next(ref calls,3),Next(ref calls,4));return calls+a[0]+a[1];", 141, 1];
        yield return ["index_snapshot", "int i=0;int[] a={0,0};(a[i++],a[i++])=(i,7);return a[0]+a[1]+i;", 11, 1];
        yield return ["ref_local", "int a=0;ref int alias=ref a;int b=0;(alias,b)=(3,4);return alias+b;", 7, 0];
        yield return ["ref_return", "int a=0;int b=0;(Ref(ref a),b)=(3,4);return a+b;", 7, 0];
        yield return ["loop", "int a=0;int b=0;for(int i=0;i<2;i++, (a,b)=(b+1,a+1)){}return a+b;", 4, 0];
        yield return ["owned_swap", "Leaf a=Make(3);Leaf b=Make(4);(a,b)=(b,a);return a.Value+b.Value;", 7, 2];
        yield return ["owned_duplicate", "Leaf a=Make(1);(a,a)=(Make(3),Make(4));return a.Value;", 4, 3];
        yield return ["owned_discard", "int tag=0;(_,tag)=Own();return tag+3;", 7, 1];
        yield return ["owned_fields", "Box a=MakeBox(1);Leaf b=Make(4);(a.Child,b)=(b,a.Child);return a.Child.Value+b.Value;", 5, 3];
        yield return ["owned_array", "Leaf[] a={Make(1),Make(2)};(a[0],a[1])=(Make(3),Make(4));return a[0].Value+a[1].Value;", 7, 5];
        yield return ["owned_reverse_ancestor", "Box b=MakeBox(1);(b.Child,b)=(Make(9),MakeBox(7));return b.Tag;", 7, 5];
        yield return ["generic", "return Swap(3,4);", 4, 0];
        yield return ["generic_owned", "Leaf result=Swap(Make(3),Make(4));return result.Value;", 4, 2];
        yield return ["result_discard", "int a=0;var result=((a,_)=(3,4));return result.Item1+result.Item2;", 7, 0];
        yield return ["rhs_before_store", "int a=1;int b=2;(a,b)=(3,a);return a+b;", 4, 0];
        yield return ["target_before_rhs", "int i=0;int b=0;int[] a={0,0};(a[i],b)=(i=1,7);return a[0]+a[1]+b;", 8, 1];
        yield return ["array_then_owner", "int[] a={0};(a[0],a)=(3,new int[1]);return a[0];", 0, 2];
        yield return ["array_struct_replace", "Pair[] a={new Pair{X=1,Y=2}};(a[0],a[0].Y)=(new Pair{X=3,Y=8},4);return a[0].X+a[0].Y;", 7, 1];
        yield return ["from_end", "int[] a={3,4};(a[^1],a[^2])=(a[0],a[1]);return a[0]*10+a[1];", 43, 1];
        yield return ["stack_span", "Span<int> a=stackalloc int[2];(a[0],a[1])=(3,4);return a[0]+a[1];", 7, 0];
        yield return ["owned_loop", "Leaf a=Make(1);Leaf b=Make(2);for(int i=0;i<2;i++,(a,b)=(b,a)){}return a.Value+b.Value;", 3, 2];
        yield return ["owned_nested", "Leaf a=Make(1);Leaf b=Make(2);int tag=0;((a,tag),b)=((Make(3),9),Make(4));return a.Value+b.Value;", 7, 4];
        yield return ["owned_rename_target", "(Leaf Child,int Tag) a=Own();int b=0;(a,b)=((Value:Make(3),Code:4),7);return a.Child.Value+a.Tag;", 7, 2];
        yield return ["conditional_reference", "int a=1;int b=2;int c=0;((true?ref a:ref b),c)=(3,4);return a+c;", 7, 0];
        yield return ["result_names", "int a=0;int b=0;var result=((a,b)=(3,4));return result.a+result.b;", 7, 0];
        yield return ["result_member_names", "Pair p=default;var result=((p.X,p.Y)=(3,4));return result.X+result.Y;", 7, 0];
        yield return ["class_array_fields", "Box[] a={MakeBox(1),MakeBox(2)};(a[0].Tag,a[1].Tag)=(3,4);return a[0].Tag+a[1].Tag;", 7, 5];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body, "static T Swap<T>(T a,T b){(a,b)=(b,a);return a;}");
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int a=0;int b=0;(a,b)=7;return 0;", "SHP3052")]
    [InlineData("int a=0;int b=0;(a,b)=(1,2,3);return 0;", "SHP3052")]
    [InlineData("int a=0;(a,var b)+=(1,2);return 0;", "SHP3052")]
    [InlineData("int a=0;int b=0;(a,b)=(X:3,X:4);return 0;", "SHP3052")]
    [InlineData("int a=0;int b=0;(a,b)=(Item2:3,Y:4);return 0;", "SHP3052")]
    [InlineData("int b=0;(3,b)=(1,2);return 0;", "SHP3004")]
    [InlineData("int a=3;int b=4;ref readonly int r=ref a;(r,b)=(1,2);return 0;", "SHP3006")]
    [InlineData("byte a=0;byte b=0;var source=(3,4);(a,b)=source;return 0;", "SHP1004")]
    [InlineData("int a;int b;(a,b)=(b,3);return 0;", "SHP2001")]
    [InlineData("Leaf a=Make(1);Leaf b=Make(2);var result=((a,b)=(Make(3),Make(4)));return 0;", "SHP3052")]
    [InlineData("Box b=MakeBox(1);int a=0;(b.Tag,a)=((b=MakeBox(2)).Tag,3);return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1);(b,b.Child)=(MakeBox(3),Make(4));return 0;", "OWN2002")]
    [InlineData("int[] a={0};(a,a[0])=(new int[1],3);return 0;", "OWN2002")]
    [InlineData("int[] a={0};int tag=0;(a[0],tag)=((a=new int[1]).Length,3);return 0;", "OWN2002")]
    [InlineData("Box[] a={MakeBox(1)};(a[0],a[0].Tag)=(MakeBox(3),4);return 0;", "OWN2002")]
    [InlineData("List<int> a=new(1){0};int tag=0;(a[0],tag)=(Grow(ref a),3);return 0;", "OWN2002")]
    [InlineData("Box[] a={MakeBox(1)};(a[0].Child,a[0].Child.Value)=(Make(3),4);return 0;", "OWN2002")]
    [InlineData("Box[] a={MakeBox(1)};Span<Box> s=a;(s[0],s[0].Tag)=(MakeBox(3),4);return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1);int[] a={0};(b,b.Child.Value)=(MakeBox(3),4);return 0;", "OWN2002")]
    [InlineData("int a=0;int b=0;(a,b)=(Sink(),3);return 0;", "SHP3052")]
    [InlineData("int[] a={0};Span<int> s=a;int b=0;(s,b)=(s,3);return 0;", "SHP3013")]
    [InlineData("List<OwnedBuffer> a=new(1){new OwnedBuffer{Values=new int[1]}};(a[0],a[0].Values[0])=(new OwnedBuffer{Values=new int[1]},3);return 0;", "OWN2002")]
    [InlineData("int[] a={0};int[] b={0};Span<int> s=true?a.AsSpan():b.AsSpan();(a,s[0])=(new int[1],3);return 0;", "OWN2002")]
    [InlineData("int a=0;var result=((a,_)=(3,4));return result._;", "SHP3003")]
    public void Invalid_targets_and_invalidated_saved_addresses_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "static void Sink(){} static int Grow(ref List<int> a){a.Add(7);return 3;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in Leaf a,ref Leaf b){(a,b)=(Make(3),Make(4));}", "SHP3006")]
    [InlineData("static Leaf Bad(ref Leaf a,Leaf b){(a,b)=(b,a);return a;}", "OWN2001")]
    [InlineData("static int Bad<T>(T a,T b){(a,b)=(a,a);return 0;}", "OWN2001")]
    [InlineData("static int Bad(in (Leaf Child,int Tag) value){Leaf a=Make(1);int b=0;(a,b)=value;return 0;}", "OWN2006")]
    public void Open_templates_and_parameter_contracts_preserve_ownership(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Overwritten_owners_and_discards_are_dropped_in_store_order()
    {
        var compilation = FrontendTests.Compile(Source("Leaf a=Make(1);(a,_)=(Make(3),Make(4));Leaf b=Make(7);return a.Value+b.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(10, result.ExitCode);
        Assert.Equal(new[]{"allocate:Leaf#1","allocate:Leaf#2","allocate:Leaf#3","drop:Leaf#1","drop:Leaf#3","allocate:Leaf#4","drop:Leaf#4","drop:Leaf#2"}, result.Events);
    }

    [Fact]
    public void Saved_element_locations_check_bounds_before_evaluating_rhs()
    {
        var compilation = FrontendTests.Compile(Source("int[] a={0};int b=0;(a[1],b)=(10/0,3);return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var panic = Assert.Throws<Sharpest.Compiler.SharpestPanicException>(() => compilation.Interpret());
        Assert.Contains("索引", panic.Message);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "array_swap" or "order" or "nested_result" or "owned_duplicate" or "owned_array" or "generic_owned")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body, "static T Swap<T>(T a,T b){(a,b)=(b,a);return a;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData("span_swap")]
    [InlineData("array_struct_replace")]
    [InlineData("conditional_reference")]
    [InlineData("class_array_fields")]
    public async Task Native_saved_addresses_handle_views_inline_replacement_and_selected_references(string name)
    {
        var item = Values().Single(c => (string)c[0] == name);
        var compilation = FrontendTests.Compile(Source((string)item[1]));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), true);
        Assert.Equal((int)item[2], (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
