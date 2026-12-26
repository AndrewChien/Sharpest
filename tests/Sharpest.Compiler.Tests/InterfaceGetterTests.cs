using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceGetterTests
{
    private const string ReadOnly = "[Sharpest.CompilerServices.ReadOnlyReceiver]";
    private const string AttributeDefinition = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private static string Source(string body,string types,string methods="") =>
        "using System;class Leaf{public int Value;}static class Program{public static int Main(){"+body+"}"+methods+"}"+types;

    public static IEnumerable<object[]> Values()
    {
        const string contract="interface I{int Value{get;}}";
        const string read="static int Read<T>(ref T value) where T:I=>value.Value;";
        yield return ["computed","Item value=new();return Read(ref value);",contract+"struct Item:I{public int Value=>7;}",read,0];
        yield return ["mutable","Item value=new(){Count=5};int a=Read(ref value);return a+value.Count-5;",contract+"struct Item:I{public int Count;public int Value{get{Count++;return Count;}}}",read,0];
        yield return ["readonly","Item value=new();return Read(in value);","interface I{"+ReadOnly+"int Value{get;}}readonly struct Item:I{public int Value=>7;}","static int Read<T>(in T value) where T:I=>value.Value;",0];
        yield return ["readonly-class","Item value=new(){Count=7};return Read(in value);","interface I{"+ReadOnly+"int Value{get;}}class Item:I{public int Count;"+ReadOnly+"public int Value=>Count;}","static int Read<T>(in T value) where T:class,I=>value.Value;",1];
        yield return ["auto","Item value=new(7);return Read(ref value);",contract+"struct Item:I{public int Value{get;}public Item(int value){Value=value;}}",read,0];
        yield return ["readonly-auto","Item value=new(7);return Read(in value);","interface I{"+ReadOnly+"int Value{get;}}struct Item:I{public int Value{get;}public Item(int value){Value=value;}}","static int Read<T>(in T value) where T:I=>value.Value;",0];
        yield return ["record","Item value=new(7);return Read(ref value);",contract+"readonly record struct Item(int Value):I;",read,0];
        yield return ["generic-auto","Item<int> value=new(7);return Read<Item<int>,int>(ref value);","interface I<U>{U Value{get;}}struct Item<U>:I<U> where U:unmanaged{public U Value{get;}public Item(U value){Value=value;}}","static U Read<T,U>(ref T value) where T:I<U> =>value.Value;",0];
        yield return ["generic-computed","Item<int> value=new(){Data=7};return Read<Item<int>,int>(ref value);","interface I<U>{U Value{get;}}struct Item<U>:I<U> where U:unmanaged{public U Data;public U Value=>Data;}","static U Read<T,U>(ref T value) where T:I<U> =>value.Value;",0];
        yield return ["generic-inherited","Item value=new();return Read<Item,int>(ref value);","interface I<U>{U Value{get;}}interface J<U>:I<U>{}struct Item:J<int>{public int Value=>7;}","static U Read<T,U>(ref T value) where T:J<U> =>value.Value;",0];
        yield return ["generic-owner","Box<Item> value=new(){Data=new()};return value.Read();",contract+"struct Item:I{public int Value=>7;}struct Box<T> where T:I{public T Data;public int Read()=>Data.Value;}","",0];
        yield return ["inherited","Item value=new();return Read(ref value);",contract+"interface J:I{}struct Item:J{public int Value=>7;}","static int Read<T>(ref T value) where T:J=>value.Value;",0];
        yield return ["diamond","Item value=new();return Read(ref value);",contract+"interface A:I{}interface B:I{}interface J:A,B{}struct Item:J{public int Value=>7;}","static int Read<T>(ref T value) where T:J=>value.Value;",0];
        yield return ["derived-property","Item value=new();return Read(ref value);",contract+"interface J:I{new int Value{get;}}struct Item:J{public int Value=>7;}","static int Read<T>(ref T value) where T:J=>value.Value;",0];
        yield return ["indexer","Item value=new();return Read(ref value,7);","interface I{int this[int i]{get;}}struct Item:I{public int this[int i]=>i;}","static int Read<T>(ref T value,int i) where T:I=>value[i];",0];
        yield return ["readonly-indexer","Item value=new();return Read(in value,7);","interface I{"+ReadOnly+"int this[int i]{get;}}struct Item:I{public readonly int this[int i]=>i;}","static int Read<T>(in T value,int i) where T:I=>value[i];",0];
        yield return ["generic-indexer","Item<int> value=new(){Data=7};return Read<Item<int>,int>(ref value);","interface I<U>{U this[int i]{get;}}struct Item<U>:I<U> where U:unmanaged{public U Data;public U this[int i]=>Data;}","static U Read<T,U>(ref T value) where T:I<U> =>value[0];",0];
        yield return ["mutable-indexer","Item value=new(){Count=3};return Read(ref value,4);","interface I{int this[int i]{get;}}struct Item:I{public int Count;public int this[int i]{get{Count+=i;return Count;}}}","static int Read<T>(ref T value,int i) where T:I=>value[i];",0];
        yield return ["index-evaluation","Item[] values={new()};int calls=0;int result=Read(values,ref calls);return calls==12?result:0;","interface I{int this[int i]{get;}}struct Item:I{public int this[int i]=>i+6;}","static int Receiver(ref int c){c=c*10+1;return 0;}static int Index(ref int c){c=c*10+2;return 1;}static int Read<T>(T[] values,ref int calls) where T:I=>values[Receiver(ref calls)][Index(ref calls)];",0];
        yield return ["owned-return","Item value=new(){Data=new(){Value=7}};Leaf old=Read(ref value);return old.Value;","interface I{Leaf Value{get;}}struct Item:I{public Leaf Data;public Leaf Value{get{Leaf old=Data;Data=new(){Value=3};return old;}}}","static Leaf Read<T>(ref T value) where T:I=>value.Value;",2];
        yield return ["owned-new-readonly","Item value=new();Leaf result=Read(in value);return result.Value;","interface I{"+ReadOnly+"Leaf Value{get;}}readonly struct Item:I{public Leaf Value=>new(){Value=7};}","static Leaf Read<T>(in T value) where T:I=>value.Value;",1];
        yield return ["owned-indexer","Item value=new();Leaf result=Read(ref value,7);return result.Value;","interface I{Leaf this[int i]{get;}}struct Item:I{public Leaf this[int i]=>new(){Value=i};}","static Leaf Read<T>(ref T value,int i) where T:I=>value[i];",1];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_match_csharp_and_hir(string name,string body,string types,string methods,int allocations)
    {
        _=name;string source=Source(body,types,methods);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+AttributeDefinition));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        Assert.DoesNotContain(c.Hir!.Functions,f=>f.Symbol.Id<0);Assert.DoesNotContain(c.Hir.Types,t=>t.IsInterface);
        c.EmitLlvm();
    }
    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(v=>new[]{v.Append(false).ToArray(),v.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,string types,string methods,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(Source(body,types,methods));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("interface I{int Value{get;}}struct Item:I{public int Value;}","","SHP3041")]
    [InlineData("interface I{int Value{get;}}struct Item:I{internal int Value=>7;}","","SHP3041")]
    [InlineData("interface I{int Value{get;}}struct Item:I{internal int Value{get;}}","","SHP3041")]
    [InlineData("interface I{int Value{get;}}struct Item:I{public static int Value=>7;}","","SHP3041")]
    [InlineData("interface I{int Value{get;}}struct Item:I{public bool Value=>true;}","","SHP3041")]
    [InlineData("interface I{int Value{get;}}struct Item:I{public int Value()=>7;}","","SHP3041")]
    [InlineData("interface I{int Value();}struct Item:I{public int Value=>7;}","","SHP3041")]
    [InlineData("interface I{Leaf Value{get;}}struct Item:I{public Leaf Value{get;}}","","SHP3041")]
    [InlineData("interface I<U>{U Value{get;}}struct Item<U>:I<U>{public U Value{get;}}","","SHP3041")]
    [InlineData("interface I{Leaf Value{get;}}readonly record struct Item(Leaf Value):I;","","SHP3041")]
    [InlineData("interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Value{get;}}struct Item:I{public int Value=>7;}","","SHP3041")]
    [InlineData("interface I{int this[int i]{get;}}struct Item:I{public int Item=>7;}","","SHP3041")]
    [InlineData("interface I{int Item{get;}}struct Item:I{public int this[int i]=>i;}","","SHP3041")]
    [InlineData("interface I{}readonly record struct Item(int Value):I(123);","","SHP0002")]
    [InlineData("interface I{int Value{get;set;}}","","SHP0002")]
    [InlineData("interface I{int Value{get;init;}}","","SHP0002")]
    [InlineData("interface I{int Value=>7;}","","SHP0002")]
    [InlineData("interface I{int Value{get=>7;}}","","SHP0002")]
    [InlineData("interface I{static abstract int Value{get;}}","","SHP0002")]
    [InlineData("interface I{int this[byte i]{get;}}","","SHP0002")]
    [InlineData("interface I{int this[int i,int j]{get;}}","","SHP0002")]
    [InlineData("interface I{ref int Value{get;}}","","SHP3040")]
    [InlineData("interface I{ReadOnlySpan<int> Value{get;}}","","SHP3040")]
    [InlineData("interface I{ReadOnlySpan<int> this[int i]{get;}}","","SHP3040")]
    [InlineData("interface I{int Value{get;}int Value();}","","SHP1003")]
    [InlineData("interface I{[Unknown]int Value{get;}}","","SHP0002")]
    [InlineData("interface I{int Value{[Sharpest.CompilerServices.ReadOnlyReceiver]get;}}","","SHP0002")]
    [InlineData("interface I{int Value{get;}}","static int Bad<T>(in T value) where T:I=>value.Value;","SHP3006")]
    [InlineData("interface I{int this[int i]{get;}}","static int Bad<T>(in T value) where T:I=>value[0];","SHP3006")]
    [InlineData("interface I{int Value{get;}}interface J{int Value{get;}}","static int Bad<T>(ref T value) where T:I,J=>value.Value;","SHP3042")]
    [InlineData("interface I{int Value{get;}}interface J{int Value();}","static int Bad<T>(ref T value) where T:I,J=>value.Value;","SHP3042")]
    [InlineData("interface I{int Value{get;}}interface J{int Value();}","static int Bad<T>(ref T value) where T:I,J=>value.Value();","SHP3042")]
    [InlineData("interface I{int this[int i]{get;}}interface J{int this[int i]{get;}}","static int Bad<T>(ref T value) where T:I,J=>value[0];","SHP3042")]
    [InlineData("interface I{int Value{get;}}","static int Bad<T>(ref T value) where T:I{value.Value=7;return 0;}","SHP3004")]
    [InlineData("interface I{int this[int i]{get;}}","static int Bad<T>(ref T value) where T:I{value[0]=7;return 0;}","SHP3004")]
    public void Invalid_declarations_and_unused_templates_are_rejected(string types,string methods,string code)
    {
        var c=FrontendTests.Compile(Source("return 0;",types,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach(var v in Values().Where(v=>((string)v[0]).StartsWith("owned",StringComparison.Ordinal)))
            yield return (Source((string)v[1],(string)v[2],(string)v[3]),(int)v[4]==2?["a1:4","a2:4","d1","d2"]:["a1:4","d1"]);
    }
}
