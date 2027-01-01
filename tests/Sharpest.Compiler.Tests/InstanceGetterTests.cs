using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InstanceGetterTests
{
    private const string Types="""
        using System;using Sharpest.CompilerServices;
        struct Value{
            public int X;public int[] Data;
            public readonly int Number=>X;
            public readonly int Twice{get{return Number+this.Number;}}
            public int Next{get{X++;return X;}}
            public readonly int this[int index]{get=>Data[index];}
            public readonly ReadOnlySpan<int> View=>Data;
            public static Value Create()=>new(){X=7,Data=new int[]{3,7}};
        }
        class Counter{public int X;public int Next{get{X++;return X;}}public int this[int i]{get{X+=i;return X;}}}
        readonly record struct Record(int X){public int Number=>X;}
        struct Item{public readonly int this[int index]=>index;}
        static class Program{
            static int Read(in Value value)=>value.Number+value[1];
            static int Index(ref int calls){calls=calls*10+2;return 1;}
            static int Receiver(ref int calls){calls=calls*10+1;return 0;}
            static int Mutable(ref Value value)=>value.Next;
        """;
    private static string Source(string body)=>Types+"public static int Main(){"+body+"}}";
    public static IEnumerable<object[]> Cases()
    {
        yield return ["readonly","var v=Value.Create();return v.Number==7&&v.Twice==14&&Read(in v)==14?0:1;"];
        yield return ["mutable","var v=Value.Create();return v.Next==8&&Mutable(ref v)==9&&v.X==9?0:1;"];
        yield return ["temporary","return Value.Create().Number==7&&Value.Create()[1]==7?0:1;"];
        yield return ["view_expression","var v=Value.Create();return v.View[1]==7?0:1;"];
        yield return ["view_disjoint_field","var v=Value.Create();var view=v.View;v.X=8;return view[1]==7&&v.Number==8?0:1;"];
        yield return ["view_last_use","var v=Value.Create();var view=v.View;int n=view[1];v.X=9;return n==7&&v.Number==9?0:1;"];
        yield return ["item_type","Item item=new();return item[7]==7?0:1;"];
        yield return ["readonly_record","Record r=new(7);return r.Number==7?0:1;"];
        yield return ["class_mutation","Counter c=new(){X=2};return c.Next==3&&c[4]==7&&c.X==7?0:1;"];
        yield return ["receiver_index_once","Value[] a={Value.Create()};int calls=0;int x=a[Receiver(ref calls)][Index(ref calls)];return calls==12&&x==7?0:1;"];
        yield return ["property_chain","var v=Value.Create();return v.View.Slice(1).Length==1?0:1;"];
        yield return ["local_shadow","var v=Value.Create();int Number=3;return Number+v.Number==10?0:1;"];
        yield return ["nested_receiver","Value[] a={Value.Create()};return a[0].Number==7&&a[0][1]==7?0:1;"];
    }
    [Theory] [MemberData(nameof(Cases))]
    public void Getters_match_csharp_and_reference(string name,string body)
    {
        _=name;var source=Source(body);
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,InstanceMethodTests.AttributeSupport));
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_getters_preserve_effects_and_evaluation_order(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var item in Cases()){
            var compilation=FrontendTests.Compile(Source((string)item[1]));Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,item[0]+".exe"),optimize);
            Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }
    [Theory]
    [InlineData("var v=Value.Create();v.Number=8;return 0;")]
    [InlineData("var v=Value.Create();v[0]=8;return 0;")]
    [InlineData("var v=Value.Create();v.Next++;return 0;")]
    [InlineData("var v=Value.Create();ref readonly int n=ref v.Number;return n;")]
    [InlineData("var v=Value.Create();var view=v.View;v.Data=new int[]{8};return view[0];")]
    [InlineData("return Value.Create().View[1];")]
    [InlineData("var view=Value.Create().View;return view[0];")]
    [InlineData("return Value.Create().Next;")]
    [InlineData("var v=Value.Create();return v[0,1];")]
    [InlineData("var v=Value.Create();return v[unknown:0];")]
    [InlineData("var v=Value.Create();return v[true];")]
    public void Invalid_reads_writes_and_borrow_escapes_are_rejected(string body)
    {
        var c=FrontendTests.Compile(Source(body));Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Theory]
    [InlineData("struct R{int x;public readonly int Bad{get{x++;return x;}}}")]
    [InlineData("struct R{int[] x;public readonly int[] Bad=>x;}")]
    [InlineData("struct R{int[] x;public readonly Span<int> Bad=>x;}")]
    [InlineData("struct R{public int Bad{get;init;}=7;}")] [InlineData("struct R{public int Bad{get=>0;init{}}}")]
    [InlineData("class R{public readonly int Bad=>0;}")]
    [InlineData("struct R{public static readonly int Bad=>0;}")]
    [InlineData("struct R{public static int this[int i]=>i;}")]
    [InlineData("struct R{public int this[ref byte i]=>i;}")]
    [InlineData("struct R{public int this[int i,int i]=>i;}")]
    [InlineData("struct R{public int this[int i=0]=>i;}")]
    [InlineData("struct R{public int this[int i]=>i;public int this[int j]=>j;}")]
    [InlineData("struct R{public int Item=>0;public int this[int i]=>i;}")]
    [InlineData("struct R{public int this[int i]=>i;public int Item=>0;}")]
    [InlineData("struct R{public int this[int i]=>i;public int Item()=>0;}")]
    [InlineData("struct R{public ref int Bad=>ref Bad;}")]
    public void Invalid_declarations_are_checked_even_when_unused(string declaration)
    {
        var c=FrontendTests.Compile("using System;"+declaration+"static class Program{static int Main()=>0;}");
        Assert.False(c.Success);Assert.NotEmpty(c.Diagnostics);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Theory]
    [InlineData("struct R{private readonly int X=>7;}static class Program{static int Main(){R r=new();return r.X;}}")]
    [InlineData("struct R{private readonly int this[int i]=>i;}static class Program{static int Main(){R r=new();return r[0];}}")]
    public void Private_getters_are_not_visible_outside_their_type(string source)=>Assert.Contains(FrontendTests.Compile(source).Diagnostics,d=>d.Code=="SHP1006");
}
