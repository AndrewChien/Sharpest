using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RefGetterTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            [System.AttributeUsage(System.AttributeTargets.Method | System.AttributeTargets.Property)]
            public sealed class ReadOnlyReceiverAttribute : System.Attribute {}
            [System.AttributeUsage(System.AttributeTargets.ReturnValue | System.AttributeTargets.Property)]
            public sealed class BorrowedFromAttribute(params string[] sources) : System.Attribute {}
        }
        """;
    private const string Item = "class Item{public int Value;public int Other;public ref int Slot=>ref Value;[ReadOnlyReceiver]public ref readonly int Frozen=>ref Value;public ref int this[int index]=>ref(index==0?ref Value:ref Other);}";
    private const string Owned = "class Item{public Leaf Value;public ref Leaf Slot=>ref Value;[ReadOnlyReceiver]public ref readonly Leaf Frozen=>ref Value;}";
    private const string Contract = "interface I{[BorrowedFrom(\"this\")]ref int Slot{get;}}";
    private const string Provider = "class Item:I{public int Value;public ref int Slot=>ref Value;}";
    private const string Read = "static ref int Read<T>(ref T item)where T:I=>ref item.Slot;";
    private static string Source(string types, string body, string methods = "") =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body = "Item item=new(){Value=7};return item.Slot;", string types = Item, string methods = "", int allocations = 1) =>
        [name, Source(types, body, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("expression");
        yield return Case("get_expression", types: "class Item{public int Value;public ref int Slot{get=>ref Value;}}");
        yield return Case("get_block", types: "class Item{public int Value;public ref int Slot{get{return ref Value;}}}");
        yield return Case("readonly", "Item item=new(){Value=7};ref readonly int saved=ref item.Frozen;return saved;");
        yield return Case("readonly_input", "Item item=new(){Value=7};return Read(in item);", methods: "static int Read(in Item item)=>item.Frozen;");
        yield return Case("indexer", "Item item=new(){Other=7};return item[1];");
        yield return Case("indexer_block", "Item item=new(){Value=7};return item[0];", "class Item{public int Value;public ref int this[int i]{get{return ref Value;}}}");
        yield return Case("readonly_indexer", "Item item=new(){Value=7};ref readonly int saved=ref item[1];return saved;", "class Item{public int Value;[ReadOnlyReceiver]public ref readonly int this[int i]{get=>ref Value;}}");
        yield return Case("assignment", "Item item=new(){Value=1};item.Slot=7;return item.Value;");
        yield return Case("updates", "Item item=new(){Value=1};item.Slot+=3;int old=item[0]++;++item.Slot;return old==4?item.Value+1:0;");
        yield return Case("ref_local", "Item item=new(){Value=1};ref int saved=ref item.Slot;saved=7;return item.Value;");
        yield return Case("ref_parameter", "Item item=new(){Value=3};Add(ref item.Slot);return item.Value;", methods: "static void Add(ref int value){value+=4;}");
        yield return Case("out_parameter", "Item item=new(){Value=1};Set(out item[0]);return item.Value;", methods: "static void Set(out int value){value=7;}");
        yield return Case("in_parameter", "Item item=new(){Value=7};return Read(in item.Frozen);", methods: "static int Read(in int value)=>value;");
        yield return Case("forward", "Item item=new(){Value=1};Read(ref item)=7;return item.Value;", methods: "static ref int Read(ref Item item)=>ref item.Slot;");
        yield return Case("implicit_forward", types: "class Item{public int Value;public ref int Source=>ref Value;public ref int Slot=>ref Source;}");
        yield return Case("generic_owner", "Item<int> item=new(){Value=1};item.Slot=7;return item.Value;", "class Item<T>{public T Value;public ref T Slot=>ref Value;}");
        yield return Case("late_generic_owner", "return Read(7);", "class Item<T>{public T Value;public ref T Slot=>ref Value;}", "static T Read<T>(T value)where T:unmanaged{Item<T> item=new(){Value=value};return item.Slot;}");
        yield return Case("struct_receiver", "Item item=new(){Child=new(){Value=1}};item.Slot=7;return item.Child.Value;", "struct Item{public Leaf Child;public ref int Slot=>ref Child.Value;}");
        yield return Case("readonly_struct_receiver", "Item item=new(new(){Value=7});return Read(in item);", "readonly struct Item{public readonly Leaf Child;public Item(Leaf child){Child=child;}public ref readonly int Slot=>ref Child.Value;}", "static int Read(in Item item)=>item.Slot;");
        yield return Case("disjoint_field", "Item item=new(){Value=7};ref int saved=ref item.Slot;item.Other=2;return saved;");
        yield return Case("last_use", "Item item=new(){Value=7};ref int saved=ref item.Slot;int result=saved;item=new(){Value=1};return result;", allocations: 2);
        yield return Case("evaluation_once", "Item[] items={new(){Value=3}};int calls=0;items[Receiver(ref calls)][Index(ref calls)]+=Right(ref calls);return calls==123&&items[0].Value==7&&items[0].Calls==1?7:0;", "class Item{public int Value;public int Calls;public ref int this[int index]{get{Calls++;return ref Value;}}}", "static int Receiver(ref int calls){calls=calls*10+1;return 0;}static int Index(ref int calls){calls=calls*10+2;return 0;}static int Right(ref int calls){calls=calls*10+3;return 4;}", 2);
        yield return Case("owned_replace", "Item item=new(){Value=new(){Value=1}};item.Slot=new(){Value=7};return item.Value.Value;", Owned, allocations: 3);
        yield return Case("owned_restore", "Item item=new(){Value=new(){Value=3}};Leaf old=Replace(ref item.Slot);return old.Value+item.Value.Value-3;", Owned, "static Leaf Replace(ref Leaf value){Leaf old=value;value=new(){Value=7};return old;}", 3);
        yield return Case("owned_readonly", "Item item=new(){Value=new(){Value=7}};ref readonly Leaf saved=ref item.Frozen;return saved.Value;", Owned, allocations: 2);
        yield return Case("interface_property", "Item item=new(){Value=1};Read(ref item)=7;return item.Value;", Contract + Provider, Read);
        yield return Case("interface_readonly", "Item item=new(){Value=7};return Read(in item);", "interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ref readonly int Slot{get;}}class Item:I{public int Value;[ReadOnlyReceiver]public ref readonly int Slot=>ref Value;}", "static ref readonly int Read<T>(in T item)where T:I=>ref item.Slot;");
        yield return Case("interface_indexer", "Item item=new(){Value=1};Read(ref item,0)=7;return item.Value;", "interface I{[BorrowedFrom(\"this\")]ref int this[int index]{get;}}class Item:I{public int Value;public ref int this[int renamed]=>ref Value;}", "static ref int Read<T>(ref T item,int index)where T:I=>ref item[index];");
        yield return Case("interface_readonly_indexer", "Item item=new(){Value=7};return Read(in item,0);", "interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ref readonly int this[int index]{get;}}class Item:I{public int Value;[ReadOnlyReceiver]public ref readonly int this[int renamed]=>ref Value;}", "static ref readonly int Read<T>(in T item,int index)where T:I=>ref item[index];");
        yield return Case("interface_generic", "Item<int> item=new(){Value=1};Read<Item<int>,int>(ref item)=7;return item.Value;", "interface I<V>{[BorrowedFrom(\"this\")]ref V Slot{get;}}class Item<V>:I<V>{public V Value;public ref V Slot=>ref Value;}", "static ref V Read<T,V>(ref T item)where T:I<V> =>ref item.Slot;");
        yield return Case("interface_inherited", "Item item=new(){Value=7};return Read(ref item);", Contract + "interface J:I{}" + Provider.Replace(":I", ":J"), Read.Replace("T:I", "T:J"));
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reference_getters_match_csharp_and_resource_lifetimes(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("class Item{public int Value;public ref int Slot=>Value;}", "SHP3009")]
    [InlineData("class Item{public ref int Slot{get{int value=1;return ref value;}}}", "SHP3010")]
    [InlineData("class Item{public static ref int Slot{get{int value=1;return ref value;}}}", "SHP3010")]
    [InlineData("class Item{public ref int Slot=>ref Slot;}", "SHP3010")]
    [InlineData("class Item{public bool Value;public ref int Slot=>ref Value;}", "SHP1004")]
    [InlineData("class Item{public int Value;[ReadOnlyReceiver]public ref int Slot=>ref Value;}", "SHP3006")]
    [InlineData("class Item{public int[] Values;public ref int this[int index]=>ref Values[index];}", "SHP3010")]
    [InlineData("class Item{public ref Span<int> Slot=>ref Slot;}", "SHP3013")]
    [InlineData("class Item{public ref int Slot{get;}}", "SHP0002")]
    [InlineData("class Item{public int Value;public ref int Slot{get=>ref Value;set{}}}", "SHP0002")]
    [InlineData("interface I{ref int Slot{get;}}", "SHP3040")]
    [InlineData("interface I{[BorrowedFrom(\"index\")]ref int this[int index]{get;}}", "SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\")]ref int Slot{get;}}", "SHP3043")]
    [InlineData("interface I{[BorrowedFrom]ref int Slot{get;}}class Item:I{public int Value;public ref int Slot=>ref Value;}", "SHP3044")]
    [InlineData(Contract + "class Item:I{public int Slot{get;}}", "SHP3041")]
    [InlineData(Contract + "readonly record struct Item(int Slot):I;", "SHP3041")]
    [InlineData(Contract + "class Item:I{public int Value;public ref readonly int Slot=>ref Value;}", "SHP3041")]
    [InlineData("interface I{[BorrowedFrom(\"this\")]ref readonly int Slot{get;}}" + Provider, "SHP3041")]
    public void Invalid_unused_declarations_and_interface_contracts_are_rejected(string types, string code) =>
        Reject(Source(types, "return 0;"), code);

    [Theory]
    [InlineData("Item item=new(){Value=1};item.Frozen=7;return 0;", "SHP3006")]
    [InlineData("Item item=new(){Value=1};ref int saved=ref item.Frozen;return saved;", "SHP3006")]
    [InlineData("Item item=new(){Value=1};ref int saved=ref item.Slot;item.Value=7;return saved;", "OWN2002")]
    [InlineData("Item item=new(){Value=1};ref int saved=ref item.Slot;item=new(){Value=7};return saved;", "OWN2002")]
    [InlineData("Item item=new(){Value=1};ref int saved=ref item[0];item.Other=7;return saved;", "OWN2002")]
    [InlineData("return Make().Frozen;", "SHP3010")]
    public void Reference_results_preserve_permissions_and_stable_sources(string body, string code) =>
        Reject(Source(Item, body, "static ref readonly int Read(in Item item)=>ref item.Frozen;static Item Make()=>new(){Value=7};"), code);

    [Theory]
    [InlineData("static int Read<T>(in Item item)=>item.Slot.Value;", "SHP3006")]
    [InlineData("static Leaf Read<T>(ref Item item)=>item.Slot;", "OWN2001")]
    public void Unused_templates_preserve_readonly_and_owned_input_restoration(string method, string code) =>
        Reject(Source(Owned, "return 0;", method), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "evaluation_once" or "owned_restore" or "interface_indexer")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_reference_getters_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Getters_use_existing_pointer_calls_and_preserve_reference_contracts()
    {
        var source = Source(Contract + Provider, "Item item=new(){Value=1};Read(ref item)=7;return item.Value;", Read);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var getter = Assert.Single(compilation.Lir!.Functions, f => f.Symbol.FullName == "Item.<get_Slot>");
        Assert.Equal(ParameterMode.Ref, getter.Symbol.ReturnMode);
        var origin = Assert.Single(getter.Symbol.BorrowReturnSources);
        Assert.Equal(0, origin.ParameterIndex);
        Assert.Equal("Value", Assert.Single(origin.Fields).Name);
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.IsInterface);
        Assert.DoesNotContain(compilation.Hir.Functions, f => f.Symbol.Id < 0);
        Assert.Contains(compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>(),
            call => ReferenceEquals(call.Function, getter.Symbol) && call.ReferenceTarget is not null);
        Assert.Contains("define internal ptr @s" + getter.Symbol.Id + "(", compilation.EmitLlvm());
    }
}
