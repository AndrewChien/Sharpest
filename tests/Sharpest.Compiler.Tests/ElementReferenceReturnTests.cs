using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ElementReferenceReturnTests
{
    private const string Helpers = "static ref int Element(ref int[] values,int index)=>ref values[index];static ref readonly int Frozen(in int[] values,int index)=>ref values[index];static ref int SpanElement(Span<int> values,int index)=>ref values[index];static ref readonly int SpanFrozen(ReadOnlySpan<int> values,int index)=>ref values[index];";
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Entry{public Leaf Child;public int Tag;}" + types +
        "static class Program{public static int Main(){" + body + "}" + Helpers + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("array_write", "int[] values={1,3};Element(ref values,1)=7;return values[1];");
        yield return Case("array_readonly", "int[] values={1,7};ref readonly int saved=ref Frozen(in values,1);return saved;");
        yield return Case("array_updates", "int[] values={1};Element(ref values,0)+=4;int old=Element(ref values,0)++;return old==5?++Element(ref values,0):0;");
        yield return Case("ref_parameter", "int[] values={3};Add(ref Element(ref values,0));return values[0];", methods: "static void Add(ref int value){value+=4;}");
        yield return Case("out_parameter", "int[] values={3};Set(out Element(ref values,0));return values[0];", methods: "static void Set(out int value){value=7;}");
        yield return Case("span_write", "int[] values={1,3};Span<int> span=values;SpanElement(span,1)=7;return values[1];");
        yield return Case("span_readonly", "int[] values={1,7};ReadOnlySpan<int> span=values;ref readonly int saved=ref SpanFrozen(span,1);return saved;");
        yield return Case("stack_span", "Span<int> span=stackalloc int[]{1,3};SpanElement(span,1)=7;return span[1];", 0);
        yield return Case("stack_readonly", "ReadOnlySpan<int> span=stackalloc int[]{1,7};return SpanFrozen(span,1);", 0);
        yield return Case("slice_offset", "int[] values={1,3,5};Span<int> span=values;SpanElement(span.Slice(1),0)=7;return values[0]==1&&values[2]==5?values[1]:0;");
        yield return Case("span_forward_local", "int[] values={1,3};Span<int> span=values;ForwardSpan(span)=7;return values[1];", methods: "static ref int ForwardSpan(Span<int> values){Span<int> tail=values.Slice(1);return ref SpanElement(tail,0);}");
        yield return Case("switch_span", "int[] values={1,3};Span<int> span=values;var selected=1 switch{_=>span};SpanElement(selected,1)=7;return values[1];");
        yield return Case("borrowed_aggregate", "ReadOnlySpan<int> values=stackalloc int[]{1,7};View view=new(values);return view[1];", 0, types: "readonly ref struct View{public readonly ReadOnlySpan<int> Values;public View(ReadOnlySpan<int> values){Values=values;}public ref readonly int this[int index]=>ref Values[index];}");
        yield return Case("from_end", "int[] values={1,3};Last(ref values,1)=7;return values[1];", methods: "static ref int Last(ref int[] values,int offset)=>ref values[^offset];");
        yield return Case("forward", "int[] values={1,3};Forward(ref values,1)=7;return values[1];", methods: "static ref int Forward(ref int[] values,int index)=>ref Element(ref values,index);");
        yield return Case("recursive", "int[] values={1,3};Recursive(ref values,1,3)=7;return values[1];", methods: "static ref int Recursive(ref int[] values,int index,int depth){if(depth==0)return ref values[index];return ref Recursive(ref values,index,depth-1);}");
        yield return Case("generic", "int[] values={1,3};Generic(ref values,1)=7;return values[1];", methods: "static ref T Generic<T>(ref T[] values,int index)=>ref values[index];");
        yield return Case("generic_owned", "Leaf[] values={new(){Value=3}};Generic(ref values,0)=new(){Value=7};return values[0].Value;", 3, "static ref T Generic<T>(ref T[] values,int index)=>ref values[index];");
        yield return Case("jagged", "int[][] values={new[]{1},new[]{3}};Nested(ref values,1,0)=7;return values[1][0];", 3, "static ref int Nested(ref int[][] values,int row,int column)=>ref values[row][column];");
        yield return Case("owned_replace", "Leaf[] values={new(){Value=3}};LeafAt(ref values,0)=new(){Value=7};return values[0].Value;", 3, "static ref Leaf LeafAt(ref Leaf[] values,int index)=>ref values[index];");
        yield return Case("owned_restore", "Leaf[] values={new(){Value=3}};Leaf old=Replace(ref LeafAt(ref values,0));return old.Value+values[0].Value-3;", 3, "static ref Leaf LeafAt(ref Leaf[] values,int index)=>ref values[index];static Leaf Replace(ref Leaf value){Leaf old=value;value=new(){Value=7};return old;}");
        yield return Case("owned_projection", "Entry[] values={new(){Child=new(){Value=3},Tag=9}};ChildValue(ref values,0)=7;return values[0].Tag==9?values[0].Child.Value:0;", 2, "static ref int ChildValue(ref Entry[] values,int index)=>ref values[index].Child.Value;");
        yield return Case("readonly_owned", "Leaf[] values={new(){Value=7}};ReadOnlySpan<Leaf> span=values;ref readonly Leaf saved=ref ReadLeaf(span,0);return saved.Value;", 2, "static ref readonly Leaf ReadLeaf(ReadOnlySpan<Leaf> values,int index)=>ref values[index];");
        yield return Case("class_indexer", "Buffer buffer=new(){Data=new[]{1,3}};buffer[1]=7;return buffer.Data[1];", 2, types: "class Buffer{public int[] Data;public ref int this[int index]=>ref Data[index];}");
        yield return Case("disjoint_field", "Buffer buffer=new(){Data=new[]{1,7}};ref int saved=ref buffer[1];buffer.Tag=3;return saved;", 2, types: "class Buffer{public int Tag;public int[] Data;public ref int this[int index]=>ref Data[index];}");
        yield return Case("interface_indexer", "Buffer buffer=new(){Data=new[]{1,3}};Read(ref buffer,1)=7;return buffer.Data[1];", 2, "static ref int Read<T>(ref T buffer,int index)where T:I=>ref buffer[index];", "interface I{[Sharpest.CompilerServices.BorrowedFrom(\"this\")]ref int this[int index]{get;}}class Buffer:I{public int[] Data;public ref int this[int renamed]=>ref Data[renamed];}");
        yield return Case("mixed_sources", "int[] values={1};int other=3;Select(ref values,ref other,false)=7;return other;", methods: "static ref int Select(ref int[] values,ref int other,bool first)=>ref(first?ref values[0]:ref other);");
        yield return Case("two_sequences", "int[] first={1},second={3};Select(ref first,ref second,false)=7;return second[0];", 2, "static ref int Select(ref int[] first,ref int[] second,bool choose){if(choose)return ref first[0];return ref second[0];}");
        yield return Case("last_use", "int[] values={7};ref int saved=ref Element(ref values,0);int result=saved;values=new[]{1};return result;", 2);
        yield return Case("evaluation_once", "int[] values={3};int calls=0;Once(ref values,Index(ref calls),ref calls)+=Right(ref calls);return calls==123&&values[0]==7?7:0;", methods: "static int Index(ref int calls){calls=calls*10+1;return 0;}static ref int Once(ref int[] values,int index,ref int calls){calls=calls*10+2;return ref values[index];}static int Right(ref int calls){calls=calls*10+3;return 4;}");
        yield return Case("list", "List<int> list=new(2);list.Add(1);list.Add(3);ListAt(ref list,1)=7;return list[1];", methods: "static ref int ListAt(ref List<int> list,int index)=>ref list[index];");
        yield return Case("zero_size", "Marker[] values={new()};return MarkerAt(ref values).Read();", 0, "static ref Marker MarkerAt(ref Marker[] values)=>ref values[0];", "readonly struct Marker{public int Read()=>7;}");
        yield return Case("static_readonly", "return StaticElement();", 0, "static ReadOnlySpan<int> Data()=>[1,7];static ref readonly int StaticElement()=>ref Data()[1];");
    }

    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.Property)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    [Theory] [MemberData(nameof(Values))]
    public void Element_references_match_values_and_resources(string name, string source, int allocations)
    {
        _ = name;
        // C# List<T> has a value indexer; use its explicit backing-span API for this comparison.
        var csharp = source.Replace("=>ref list[index];", "=>ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list)[index];");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(csharp, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("static ref int Bad(){int[] values={7};return ref values[0];}", "SHP3010")]
    [InlineData("static ref int Bad(int[] values)=>ref values[0];", "SHP3010")]
    [InlineData("static ref int Bad(){Span<int> values=stackalloc int[]{7};return ref values[0];}", "SHP3010")]
    [InlineData("static ref int Bad(){Span<int> values=[7];return ref values[0];}", "SHP3010")]
    [InlineData("static ref readonly int Bad(){Leaf[] values={new(){Value=7}};return ref values[0].Value;}", "SHP3010")]
    [InlineData("static ref int Bad(in int[] values)=>ref values[0];", "SHP3006")]
    [InlineData("static ref int Bad(ReadOnlySpan<int> values)=>ref values[0];", "SHP3006")]
    [InlineData("static ref int Bad(ref int[] values,bool choose){int[] local={7};return ref(choose?ref values[0]:ref local[0]);}", "SHP3010")]
    public void Invalid_unused_element_sources_are_rejected(string method, string code) => Reject(Source("return 0;", method), code);

    [Theory]
    [InlineData("int[] values={1,7};ref int saved=ref Element(ref values,1);values=new[]{3};return saved;", "OWN2002")]
    [InlineData("int[] values={1,7};ref int saved=ref Element(ref values,1);values[0]=3;return saved;", "OWN2002")]
    [InlineData("int[] values={1,7};ref readonly int saved=ref Frozen(in values,1);Element(ref values,0)=3;return saved;", "OWN2002")]
    [InlineData("int[] values={1,7};ref int saved=ref Frozen(in values,1);return saved;", "SHP3006")]
    [InlineData("int[] values={1,7};ReadOnlySpan<int> span=values;SpanFrozen(span,1)=3;return 0;", "SHP3006")]
    [InlineData("int[] values={1,7};Span<int> span=values;ref int saved=ref SpanElement(span,1);span.Fill(3);return saved;", "OWN2002")]
    [InlineData("return Frozen(new[]{7},0);", "SHP3010")]
    [InlineData("return SpanFrozen(new int[]{7},0);", "SHP3010")]
    public void Results_preserve_readonly_and_whole_collection_protection(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("Leaf[] values={new(){Value=7}};Leaf moved=LeafAt(ref values,0);return moved.Value;", "SHP3014")]
    [InlineData("Leaf[] values={new(){Value=7}};ref Leaf saved=ref LeafAt(ref values,0);Leaf moved=saved;return moved.Value;", "SHP3014")]
    [InlineData("Leaf[] values={new(){Value=7}};ref Leaf saved=ref LeafAt(ref values,0);values[0]=new(){Value=3};return saved.Value;", "OWN2002")]
    public void Owned_element_identity_and_move_restrictions_survive_calls(string body, string code) =>
        Reject(Source(body, "static ref Leaf LeafAt(ref Leaf[] values,int index)=>ref values[index];"), code);

    [Fact]
    public void A_live_list_element_prevents_growth_or_clear()
    {
        const string prefix = "List<int> list=new(1);list.Add(7);ref int saved=ref ListAt(ref list,0);";
        const string method = "static ref int ListAt(ref List<int> list,int index)=>ref list[index];";
        Reject(Source(prefix + "list.Add(3);return saved;", method), "OWN2002");
        Reject(Source(prefix + "list.Clear();return saved;", method), "OWN2002");
    }

    [Fact]
    public void Every_candidate_stays_protected_even_with_a_constant_selector()
    {
        const string method = "static ref int Select(ref int[] first,ref int[] second,bool choose)=>ref(choose?ref first[0]:ref second[0]);";
        Reject(Source("int[] first={1},second={7};ref int saved=ref Select(ref first,ref second,false);first[0]=3;return saved;", method), "OWN2002");
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "evaluation_once" or "owned_restore" or "slice_offset" or "interface_indexer" or "jagged" or "owned_projection")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_element_pointers_preserve_offsets_and_effects(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory] [InlineData(-1, false)] [InlineData(-1, true)] [InlineData(1, false)] [InlineData(1, true)]
    public async Task Returned_element_addresses_still_check_bounds(int index, bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};return Element(ref values," + index + ");"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "bounds.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Element_contracts_preserve_fixed_anchors_and_actual_pointer_results()
    {
        var source = (string)Values().Single(row => (string)row[0] == "disjoint_field")[1];
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var getter = Assert.Single(compilation.Lir!.Functions, f => f.Symbol.FullName == "Buffer.<get_Item>");
        var origin = Assert.Single(getter.Symbol.BorrowReturnSources);
        Assert.True(origin.IsWholeSource);
        Assert.Equal(0, origin.ParameterIndex);
        Assert.Equal("Data", Assert.Single(origin.Fields).Name);
        Assert.Contains(getter.Blocks.SelectMany(b => b.Instructions).OfType<LirElementAddress>(), address => address.Target.Type == TypeSymbol.Int);
        Assert.Contains(compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>(), call =>
            ReferenceEquals(call.Function, getter.Symbol) && call.ReferenceTarget is not null);
        Assert.Contains("define internal ptr @s" + getter.Symbol.Id + "(", compilation.EmitLlvm());
    }
}
