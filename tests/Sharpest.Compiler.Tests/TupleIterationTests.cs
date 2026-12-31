using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TupleIterationTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        using Sharpest.Collections;
        class Leaf{public int Value;}
        struct Pair{public int X;public int Y;}
        static class Program{
            static Leaf Make(int value)=>new Leaf{Value=value};
            static int Take(Leaf value)=>value.Value;
            static int Read(in Leaf value)=>value.Value;
            static (int A,int B)[] Numbers()=>new (int A,int B)[]{(1,2),(3,4)};
            static (int A,int B)[] Once(ref int calls){calls++;return Numbers();}
            static (Leaf Child,int Tag)[] Owned()=>new (Leaf Child,int Tag)[]{(Make(3),4),(Make(5),6)};
            static int Tags<T>((T Child,int Tag)[] items){int sum=0;foreach(var(value,tag) in items)sum+=tag;return sum;}
            static Leaf First(){foreach(var(child,tag) in Owned().IntoIter())return child;return Make(0);}
        """ + extra + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array", "int sum=0;foreach(var(a,b) in Numbers())sum+=a+b;return sum;", 10, 1];
        yield return ["explicit", "int sum=0;foreach((int a,int b) in Numbers())sum+=a+b;return sum;", 10, 1];
        yield return ["mixed", "int sum=0;foreach((var a,int b) in Numbers())sum+=a+b;return sum;", 10, 1];
        yield return ["nested", "var items=new ((int,int),int)[]{((3,4),9)};int sum=0;foreach(var((a,b),c) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["typed_nested", "var items=new ((int,int),int)[]{((3,4),9)};int sum=0;foreach(((int a,int b),var c) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["long", "var items=new (int,int,int,int,int,int,int,int,int)[]{(3,1,2,3,4,5,6,4,8)};int sum=0;foreach(var(a,_,_,_,_,_,_,b,_) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["discard", "int sum=0;foreach(var(_,b) in Numbers())sum+=b;return sum;", 6, 1];
        yield return ["typed_discard", "int sum=0;foreach((var _,int b) in Numbers())sum+=b;return sum;", 6, 1];
        yield return ["bare_discard", "int sum=0;foreach((_,int b) in Numbers())sum+=b;return sum;", 6, 1];
        yield return ["existing_underscore", "int _=7;foreach(var(_,b) in Numbers()){}return _;", 7, 1];
        yield return ["all_discard", "int sum=0;foreach(var(_,_) in Numbers())sum++;return sum;", 2, 1];
        yield return ["empty", "int sum=0;foreach(var(a,b) in new (int,int)[0])sum++;return sum;", 0, 0];
        yield return ["once", "int calls=0;int sum=0;foreach(var(a,b) in Once(ref calls))sum+=a+b;return sum+calls;", 11, 1];
        yield return ["break", "int sum=0;foreach(var(a,b) in Numbers()){sum+=a+b;break;}return sum;", 3, 1];
        yield return ["continue", "int sum=0;foreach(var(a,b) in Numbers()){if(a==1)continue;sum+=a+b;}return sum;", 7, 1];
        yield return ["return", "foreach(var(a,b) in Numbers())return a+b;return 0;", 3, 1];
        yield return ["siblings", "int sum=0;foreach(var(a,b) in Numbers())sum+=a+b;foreach(var(a,b) in Numbers())sum+=a+b;return sum;", 20, 2];
        yield return ["nested_loops", "int sum=0;foreach(var(a,b) in Numbers()){foreach(var(c,d) in Numbers())sum+=a+b+c+d;}return sum;", 40, 3];
        yield return ["copy_local", "int sum=0;foreach(var(a,b) in Numbers()){int copy=a;copy++;sum+=copy+b;}return sum;", 12, 1];
        yield return ["promote", "var items=new (byte,char)[]{((byte)3,(char)4)};int sum=0;foreach((int a,int b) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["nullable", "var items=new (int?,int)[]{(null,7)};int sum=0;foreach(var(a,b) in items)sum+=(a??0)+b;return sum;", 7, 1];
        yield return ["list", "List<(int,int)> items=new(4){(3,4)};int sum=0;foreach(var(a,b) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["span", "var items=Numbers();Span<(int A,int B)> view=items;int sum=0;foreach(var(a,b) in view.Slice(1))sum+=a+b;return sum;", 7, 1];
        yield return ["readonly_span", "var items=Numbers();ReadOnlySpan<(int A,int B)> view=items;int sum=0;foreach(var(a,b) in view)sum+=a+b;return sum;", 10, 1];
        yield return ["stack_span", "Span<(int,int)> items=stackalloc (int,int)[1];items[0]=(3,4);int sum=0;foreach(var(a,b) in items)sum+=a+b;return sum;", 7, 0];
        yield return ["copy_consuming", "int sum=0;foreach(var(a,b) in Numbers().IntoIter())sum+=a+b;return sum;", 10, 1];
        yield return ["owned_borrow", "var items=Owned();int sum=0;foreach(var(child,tag) in items)sum+=Read(in child)+tag;return sum+items.Length;", 20, 3];
        yield return ["owned_explicit", "int sum=0;foreach((Leaf child,int tag) in Owned())sum+=child.Value+tag;return sum;", 18, 3];
        yield return ["owned_list", "List<(Leaf Child,int Tag)> items=new(3){(Make(3),4),(Make(5),6)};int sum=0;foreach(var(child,tag) in items)sum+=child.Value+tag;return sum;", 18, 3];
        yield return ["owned_span", "var items=Owned();ReadOnlySpan<(Leaf Child,int Tag)> view=items;int sum=0;foreach(var(child,tag) in view)sum+=child.Value+tag;return sum;", 18, 3];
        yield return ["owned_discard_borrow", "int sum=0;foreach(var(_,tag) in Owned())sum+=tag;return sum;", 10, 3];
        yield return ["generic_borrow", "return Tags(Owned());", 10, 3];
        yield return ["owned_consume", "int sum=0;foreach(var(child,tag) in Owned().IntoIter())sum+=Take(child)+tag;return sum;", 18, 3];
        yield return ["owned_break", "int sum=0;foreach(var(child,tag) in Owned().IntoIter()){sum+=Take(child)+tag;break;}return sum;", 7, 3];
        yield return ["owned_continue", "int sum=0;foreach(var(child,tag) in Owned().IntoIter()){if(tag==4)continue;sum+=child.Value+tag;}return sum;", 11, 3];
        yield return ["owned_mutate", "int sum=0;foreach(var(child,tag) in Owned().IntoIter()){child.Value++;sum+=child.Value+tag;}return sum;", 20, 3];
        yield return ["owned_discard_consume", "int sum=0;foreach(var(_,tag) in Owned().IntoIter()){Leaf scratch=Make(tag);sum+=scratch.Value;}return sum;", 10, 5];
        yield return ["owned_nested_consume", "var items=new ((Leaf,int),int)[]{((Make(3),4),7)};int sum=0;foreach(var((child,tag),code) in items.IntoIter())sum+=Take(child)+tag;return sum;", 7, 2];
        yield return ["owned_return", "Leaf result=First();return result.Value;", 3, 3];
        yield return ["owned_nested_borrow", "var items=new ((Leaf Child,int Tag) Pair,int Code)[]{((Make(3),4),7)};int sum=0;foreach(var((child,tag),code) in items)sum+=child.Value+tag;return sum;", 7, 2];
        yield return ["copy_subtuple", "var items=new ((int A,int B) Pair,Leaf Child)[]{((3,4),Make(7))};int sum=0;foreach(var(pair,child) in items)sum+=pair.A+pair.B;return sum;", 7, 2];
        yield return ["reserved_empty", "int sum=0;foreach(var(child,tag) in new List<(Leaf,int)>(4))sum++;return sum;", 0, 1];
        yield return ["reserved_empty_consuming", "int sum=0;foreach(var(child,tag) in new List<(Leaf,int)>(4).IntoIter())sum++;return sum;", 0, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, IterationCases.CSharpAdapter, LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("foreach(var(a,b) in Numbers())a=3;return 0;", "SHP3006")]
    [InlineData("foreach(var(a,b) in Numbers())a++;return 0;", "SHP3006")]
    [InlineData("foreach(var(a,b) in Numbers()){ref int r=ref a;}return 0;", "SHP3006")]
    [InlineData("int a=0;foreach(var(a,b) in Numbers()){}return 0;", "SHP1003")]
    [InlineData("foreach(var(a,a) in Numbers()){}return 0;", "SHP1003")]
    [InlineData("foreach(var(a,b) in Numbers()){int a=7;}return 0;", "SHP1003")]
    [InlineData("foreach(var(a,b) in Numbers()){foreach(var(a,c) in Numbers()){}}return 0;", "SHP1003")]
    [InlineData("foreach(var(a,b) in Numbers()){}return a;", "SHP1002")]
    [InlineData("foreach(var(a,b) in new int[]{3,4}){}return 0;", "SHP3052")]
    [InlineData("foreach(var(a,b,c) in Numbers()){}return 0;", "SHP3052")]
    [InlineData("int a=0;foreach((a,var b) in Numbers()){}return 0;", "SHP3052")]
    [InlineData("int _=9;foreach((_,int b) in Numbers()){}return 0;", "SHP3052")]
    [InlineData("foreach((byte a,byte b) in Numbers()){}return 0;", "SHP1004")]
    [InlineData("foreach(var(child,tag) in Owned())child.Value++;return 0;", "SHP3006")]
    [InlineData("foreach(var(child,tag) in Owned())Take(child);return 0;", "SHP3014")]
    [InlineData("var items=Owned();foreach(var(child,tag) in items){items=Owned();int n=child.Value;}return 0;", "OWN2002")]
    [InlineData("List<(Leaf,int)> items=new(2){(Make(3),4)};foreach(var(child,tag) in items)items.Add((Make(5),6));return 0;", "OWN2002")]
    [InlineData("var items=Owned();foreach(var(child,tag) in items.IntoIter()){}return items.Length;", "OWN2001")]
    [InlineData("foreach(var(child,tag) in Owned().IntoIter()){Take(child);Take(child);}return 0;", "OWN2001")]
    [InlineData("foreach(var(child,tag) in Owned().IntoIter())child=Make(7);return 0;", "SHP3006")]
    public void Invalid_patterns_moves_and_binding_writes_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad<T>((T Value,int Tag)[] items){foreach(var(value,tag) in items.IntoIter()){T a=value;T b=value;}}", "OWN2001")]
    [InlineData("static T Bad<T>((T Value,int Tag)[] items,T fallback){foreach(var(value,tag) in items)return value;return fallback;}", "SHP3014")]
    [InlineData("static void Bad(in OwnedIterator<(Leaf Child,int Tag)> items){foreach(var(child,tag) in items){}}", "OWN2006")]
    [InlineData("static void Bad(ref OwnedIterator<(Leaf Child,int Tag)> items){foreach(var(child,tag) in items){}}", "OWN2001")]
    [InlineData("static ref readonly int Bad((int A,int B)[] items){foreach(var(a,b) in items)return ref a;int result=0;return ref result;}", "SHP3010")]
    [InlineData("static ReadOnlySpan<int> Bad(in (int[] Data,int Tag)[] items){foreach(var(data,tag) in items){ReadOnlySpan<int> result=data;return result;}return ReadOnlySpan<int>.Empty;}", "SHP3010")]
    public void Open_templates_parameter_contracts_and_borrow_escapes_are_checked(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Consuming_discards_are_dropped_before_the_body_allocates()
    {
        var compilation = FrontendTests.Compile(Source("foreach(var(_,tag) in Owned().IntoIter()){Leaf scratch=Make(tag);}return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(new[]{"allocate:Leaf#2","allocate:Leaf#3","drop:Leaf#2","allocate:Leaf#4","drop:Leaf#4","drop:Leaf#3","allocate:Leaf#5","drop:Leaf#5"}, result.Events.Where(e => e.Contains("Leaf#")));
    }

    [Fact]
    public void Borrowed_discards_remain_owned_by_the_container_until_the_loop_ends()
    {
        var compilation = FrontendTests.Compile(Source("foreach(var(_,tag) in Owned()){Leaf scratch=Make(tag);}return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(new[]{"allocate:Leaf#2","allocate:Leaf#3","allocate:Leaf#4","drop:Leaf#4","allocate:Leaf#5","drop:Leaf#5","drop:Leaf#2","drop:Leaf#3"}, result.Events.Where(e => e.Contains("Leaf#")));
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "span" or "owned_borrow" or "owned_nested_consume" or "owned_discard_consume" or "owned_return")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
