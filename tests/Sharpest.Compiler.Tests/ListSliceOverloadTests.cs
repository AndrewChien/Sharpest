using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListSliceOverloadTests
{
    private static string Source(string methods,string body="Item item=new();return item is [1,..var part]?part:0;",string types="",string helpers="") =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}struct Item{public int Length=>3;public int this[int index]=>index+1;"+methods+"}"+types+
        "static class Program{public static int Main(){"+body+"}"+helpers+"}";
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string ItemShape = "public int Length=>3;public int this[int index]=>index+1;";
    private static string Program(string types,string body,string helpers="") =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}"+types+
        "static class Program{public static int Main(){"+body+"}"+helpers+"}";
    private static object[] Case(string name,string types,string body="Item item=new();return item is[1,..var part]?part:0;",string helpers="",int allocations=0) =>
        [name,Program(types,body,helpers),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("second_overload","struct Item{"+ItemShape+"public int Slice(bool a,bool b)=>0;public int Slice(int start,int count)=>start+count+4;}");
        yield return Case("first_overload","struct Item{"+ItemShape+"public int Slice(int start,int count)=>7;public int Slice(bool a,bool b)=>0;}");
        yield return Case("all_other_shapes","struct Item{"+ItemShape+"public int Slice(in int a,in int b)=>0;public int Slice(int a,int b,int extra=0)=>0;public int Slice<T>(T a,T b)=>0;public int Slice(int? a,int? b)=>0;public int Slice(int a,int b)=>7;}");
        yield return Case("generic_same_parameters","struct Item{"+ItemShape+"public int Slice<T>(int a,int b)=>0;public int Slice(int a,int b)=>7;}");
        yield return Case("private_unrelated","struct Item{"+ItemShape+"private int Slice(bool a,bool b)=>0;public int Slice(int a,int b)=>7;}");
        yield return Case("static_unrelated","struct Item{"+ItemShape+"public static int Slice(bool a,bool b)=>0;public int Slice(int a,int b)=>7;}");
        yield return Case("generic_owner","struct Box<T>where T:unmanaged{"+ItemShape+"public int Slice(T a,int b)=>0;public int Slice(int a,int b)=>7;}","Box<int> item=new();return item is[1,..var part]?part:0;");
        yield return Case("generic_owner_template","struct Box<T>where T:unmanaged{"+ItemShape+"public int Slice(T a,int b)=>0;public int Slice(int a,int b)=>7;public int Read()=>this is[1,..var part]?part:0;}","Box<int> item=new();return item.Read();");
        yield return Case("interface_reordered","interface I{int Length{get;}int this[int index]{get;}int Slice(int start,int count);int Slice(bool a,bool b);}struct Item:I{"+ItemShape+"public int Slice(bool x,bool y)=>0;public int Slice(int x,int y)=>7;}","Item item=new();return Read(item);","static int Read<T>(T item)where T:unmanaged,I=>item is[1,..var part]?part:0;");
        yield return Case("interface_extra_shape","interface I{int Length{get;}int this[int index]{get;}int Slice(int start,int count);}struct Item:I{"+ItemShape+"public int Slice<T>(int a,int b)=>0;public int Slice(bool x,bool y)=>0;public int Slice(int x,int y)=>7;}","Item item=new();return Read(item);","static int Read<T>(T item)where T:unmanaged,I=>item is[1,..var part]?part:0;");
        yield return Case("generic_interface","interface I<V>{int Length{get;}int this[int index]{get;}V Slice(int start,int count);int Slice(bool a,bool b);}struct Item:I<int>{"+ItemShape+"public int Slice(bool x,bool y)=>0;public int Slice(int x,int y)=>7;}","Item item=new();return Read<Item,int>(item);","static V Read<C,V>(C item)where C:unmanaged,I<V>where V:unmanaged{if(item is[1,..var part])return part;return default;}");
        yield return Case("generic_local","interface I{int Length{get;}int this[int index]{get;}int Slice(int start,int count);int Slice(bool a,bool b);}struct Item:I{"+ItemShape+"public int Slice(bool x,bool y)=>0;public int Slice(int x,int y)=>7;}","static int Read<T>(T item)where T:unmanaged,I=>item is[1,..var part]?part:0;Item item=new();return Read(item);");
        yield return Case("owned_array_result","struct Item{"+ItemShape+"public int[] Slice(bool a,bool b)=>new int[0];public int[] Slice(int start,int count)=>new[]{start+count+4};}","Item item=new();return item is[1,..var part]?part[0]:0;",allocations:1);
        yield return Case("owned_object_result","struct Item{"+ItemShape+"public Leaf Slice(bool a,bool b)=>new();public Leaf Slice(int start,int count)=>new(){Value=7};}","Item item=new();return item is[1,..var part]?part.Value:0;",allocations:1);
        yield return Case("nested_array_pattern","struct Item{"+ItemShape+"public int[] Slice(bool a,bool b)=>new int[0];public int[] Slice(int start,int count)=>new[]{3,4};}","Item item=new();return item is[1,..[var a,var b]]?a+b:0;",allocations:1);
        yield return Case("short_circuit","class Item{public int Calls;public int Length=>3;public int this[int index]{get{Calls=Calls*10+index+2;return index+1;}}public int Slice(bool a,bool b)=>0;public int Slice(int a,int b){Calls=Calls*10+5;return 7;}}","Item item=new();bool found=item is[9,..var part];return !found&&item.Calls==2?7:0;",allocations:1);
        yield return Case("receiver_once_order","class Item{public int Calls;public int Length{get{Calls=Calls*10+1;return 3;}}public int this[int index]{get{Calls=Calls*10+index+2;return index+1;}}public int Slice(bool a,bool b)=>0;public int Slice(int a,int b){Calls=Calls*10+5;return a+b+5;}}","Item item=new();int calls=0;bool found=Once(ref item,ref calls)is[1,..7,3];return found&&item.Calls==1254&&calls==1?7:0;","static ref Item Once(ref Item item,ref int calls){calls++;return ref item;}",1);
        yield return Case("readonly_copy","struct Item{"+ItemShape+"public int Calls;public int Slice(bool a,bool b)=>0;public int Slice(int a,int b){Calls++;return 7;}}","Item item=new();int value=Read(in item);return item.Calls==0?value:0;","static int Read(in Item item)=>item is[1,..var part]?part:0;");
        yield return Case("switch_expression","struct Item{"+ItemShape+"public int Slice(bool a,bool b)=>0;public int Slice(int a,int b)=>7;}","Item item=new();return item switch{[1,..var part]=>part,_=>0};");
        yield return Case("switch_statement","struct Item{"+ItemShape+"public int Slice(bool a,bool b)=>0;public int Slice(int a,int b)=>7;}","Item item=new();switch(item){case [1,..var part]:return part;default:return 0;}");
        yield return Case("borrowed_view","readonly ref struct Item{public readonly ReadOnlySpan<int> Values;public Item(ReadOnlySpan<int> values){Values=values;}public int Length=>Values.Length;public int this[int index]=>Values[index];public ReadOnlySpan<int> Slice(bool a,bool b)=>ReadOnlySpan<int>.Empty;public ReadOnlySpan<int> Slice(int a,int b)=>Values.Slice(a,b);}","int[] values=[1,3,4];Item item=new(values);return item is[1,..[var a,var b]]?a+b:0;",allocations:1);
        yield return Case("interface_view_contract","interface I{[ReadOnlyReceiver]int Length{get;}[ReadOnlyReceiver]int this[int index]{get;}[ReadOnlyReceiver][return:BorrowedFrom(\"this\")]ReadOnlySpan<int> Slice(int start,int count);int Slice(bool a,bool b);}class Item:I{public int[] Values;[ReadOnlyReceiver]public int Length=>Values.Length;[ReadOnlyReceiver]public int this[int index]=>Values[index];public int Slice(bool a,bool b)=>0;[ReadOnlyReceiver]public ReadOnlySpan<int> Slice(int a,int b){ReadOnlySpan<int> view=Values;return view.Slice(a,b);}}","Item item=new(){Values=new[]{1,3,4}};return Read(in item);","static int Read<T>(in T item)where T:class,I=>item is[1,..[var a,var b]]?a+b:0;",2);
        yield return Case("ref_copy_result","class Item{"+ItemShape+"public int Value;public int Slice(bool a,bool b)=>0;public ref int Slice(int a,int b)=>ref Value;}","Item item=new(){Value=7};return item is[1,..var part]?part:0;",allocations:1);
        yield return Case("ref_readonly_copy_result","class Item{"+ItemShape+"public int Value;public int Slice(bool a,bool b)=>0;public ref readonly int Slice(int a,int b)=>ref Value;}","Item item=new(){Value=7};return item is[1,..var part]?part:0;",allocations:1);
        yield return Case("ref_owned_query","class Item{"+ItemShape+"public Leaf Child;public int Slice(bool a,bool b)=>0;public ref Leaf Slice(int a,int b)=>ref Child;}","Item item=new(){Child=new(){Value=7}};bool found=item is[1,..{Value:7}];return found?item.Child.Value:0;",allocations:2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Slice_overloads_match_csharp_and_resources(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+Attributes));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions,f=>f.Symbol.Id<0);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "interface_view_contract" or "ref_owned_query")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_slice_overloads_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("public int Slice(in int a,in int b)=>7;public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("public int Slice(int a,int b,int extra=7)=>extra;public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("public int Slice<T>(T a,T b)=>7;public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("public int Slice(int? a,int? b)=>7;public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("public static int Slice(int a,int b)=>7;public int Slice(bool a,bool b)=>0;", "SHP3055")]
    [InlineData("private int Slice(int a,int b)=>7;public int Slice(bool a,bool b)=>0;", "SHP1006")]
    [InlineData("public void Slice(int a,int b){}public int Slice(bool a,bool b)=>0;", "SHP3055")]
    public void Invalid_slice_shapes_are_rejected(string methods,string code)
    {
        var compilation=FrontendTests.Compile(Source(methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("class Item{"+ItemShape+"public Leaf Child;public int Slice(bool a,bool b)=>0;public ref Leaf Slice(int a,int b)=>ref Child;}", "Item item=new(){Child=new(){Value=7}};return item is[1,..var part]?part.Value:0;", "", "SHP3029")]
    [InlineData("class Item{"+ItemShape+"public int Slice(bool a,bool b)=>0;public int Slice(int a,int b)=>7;}", "return 0;", "static int Bad(in Item item)=>item is[1,..var part]?part:0;", "SHP3006")]
    [InlineData("class Item{"+ItemShape+"public int[] Slice(bool a,bool b)=>new int[0];public int[] Slice(int a,int b)=>new[]{7};}", "Item item=new();if(item is[9,..var part]){}return part[0];", "", "SHP2001")]
    [InlineData("readonly ref struct Item{public readonly ReadOnlySpan<int> Values;public Item(ReadOnlySpan<int> values){Values=values;}public int Length=>Values.Length;public int this[int i]=>Values[i];public ReadOnlySpan<int> Slice(bool a,bool b)=>ReadOnlySpan<int>.Empty;public ReadOnlySpan<int> Slice(int a,int b)=>Values.Slice(a,b);}", "int[] values=[1,7];Item item=new(values);return item is[1,..var part]?part[0]:0;", "", "SHP3029")]
    public void Effects_and_capture_lifetimes_are_checked(string types,string body,string helpers,string code)
    {
        var compilation=FrontendTests.Compile(Program(types,body,helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Interface_slice_overloads_emit_the_matching_direct_call()
    {
        var source=Program("interface I{int Length{get;}int this[int index]{get;}int Slice(int start,int count);int Slice(bool a,bool b);}struct Item:I{"+ItemShape+"public int Slice(bool x,bool y)=>0;public int Slice(int x,int y)=>7;}",
            "Item item=new();return Read(item);", "static int Read<T>(T item)where T:unmanaged,I=>item is[1,..var part]?part:0;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var instance=Assert.Single(compilation.Lir!.Functions,f=>f.Symbol.TypeArguments.Count!=0);
        var target=Assert.Single(compilation.Lir.Functions,f=>f.Symbol.Container=="Item"&&f.Symbol.SourceName=="Slice"&&f.Symbol.Parameters[1].Type==TypeSymbol.Int);
        Assert.Single(instance.Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>(),call=>ReferenceEquals(call.Function,target.Symbol));
        Assert.DoesNotContain(compilation.Lir.Functions,f=>f.Symbol.Id<0||f.Symbol.Container=="<constraint>");
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("public int Slice(int start,int count)=>start+count+4;")]
    public void Actual_csharp_accepts_slice_call_shapes(string methods)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(Source(methods)+Attributes));
    }

    [Theory]
    [InlineData("public int Slice(in int start,in int count)=>start+count+4;")]
    [InlineData("public int Slice(int start,int count,int extra=7)=>extra;")]
    [InlineData("public int Slice<T>(T start,T count)=>7;")]
    [InlineData("public int Slice(int? start,int? count)=>7;")]
    public void Actual_csharp_requires_the_slice_pattern_shape(string methods)
    {
        Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(Source(methods)+Attributes));
    }

    [Fact]
    public void Actual_csharp_accepts_a_reference_slice_result()
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(Source(
            "public int[] Values;public ref int Slice(int start,int count)=>ref Values[0];",
            "Item item=new(){Values=new[]{7}};return item is[1,..var part]?part:0;")+Attributes));
    }
}
