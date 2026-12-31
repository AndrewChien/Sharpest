using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceOverloadTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            public sealed class ReadOnlyReceiverAttribute : System.Attribute {}
            [System.AttributeUsage(System.AttributeTargets.ReturnValue | System.AttributeTargets.Property)]
            public sealed class BorrowedFromAttribute(params string[] sources) : System.Attribute {}
        }
        """;
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}static class Program{public static int Main(){"+body+"}"+methods+"}"+types;
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        const string contract = "interface I{int Pick(int value);int Pick(bool value);}";
        const string item = "struct Item:I{public int Pick(bool other)=>0;public int Pick(int other)=>other;}";
        const string read = "static int Read<T>(ref T item) where T:I=>item.Pick(7);";
        yield return Case("reordered", contract+item, read, "Item item=new();return Read(ref item);");
        yield return Case("direct_implementation", contract+item, "", "Item item=new();return item.Pick(7);");
        yield return Case("extra_overload", "interface I{int Pick(byte value);}struct Item:I{public int Pick(int other)=>3;public int Pick(byte other)=>7;}", "static int Read<T>(ref T item) where T:I=>item.Pick(1);", "Item item=new();return item.Pick(1)==3?Read(ref item):0;");
        yield return Case("conversion", "interface I{int Pick(byte value);int Pick(int value);}struct Item:I{public int Pick(int other)=>7;public int Pick(byte other)=>0;}", "static int Read<T>(ref T item) where T:I=>item.Pick(1);", "Item item=new();return Read(ref item);");
        yield return Case("arity", "interface I{int Pick();int Pick(int value);}struct Item:I{public int Pick(int other)=>0;public int Pick()=>7;}", "static int Read<T>(ref T item) where T:I=>item.Pick();", "Item item=new();return Read(ref item);");
        yield return Case("named_defaults", "interface I{int Pick(int first=3,int second=4);int Pick(bool value);}struct Item:I{public int Pick(bool other)=>0;public int Pick(int a=11,int b=12)=>a+b;}", "static int Read<T>(ref T item) where T:I=>item.Pick(first:3);", "Item item=new();return Read(ref item);");
        yield return Case("receiver_argument_order", "interface I{int Pick(int first,int second);int Pick(bool value);}struct Item:I{public int Pick(bool other)=>0;public int Pick(int a,int b)=>7;}", "static int Mark(ref int trace,int n){trace=trace*10+n;return n;}static int Read<T>(T[] items,ref int trace)where T:unmanaged,I=>items[Mark(ref trace,1)-1].Pick(second:Mark(ref trace,2),first:Mark(ref trace,3));", "Item[] items=[new()];int trace=0;int result=Read(items,ref trace);return trace==123?result:0;");
        yield return Case("generic_interface", "interface I<V>{V Pick(V value);int Pick(bool value);}struct Item<V>:I<V> where V:unmanaged{public int Pick(bool other)=>0;public V Pick(V other)=>other;}", "static V Read<C,V>(ref C item,V value)where C:I<V> =>item.Pick(value);", "Item<int> item=new();return Read<Item<int>,int>(ref item,7);");
        yield return Case("generic_owner", "interface I<V>{V Pick(V value);int Pick(bool value);}struct Item:I<int>{public int Pick(bool other)=>0;public int Pick(int other)=>other;}struct Wrapper<C,V>where C:I<V>{public C Item;public V Read(V input)=>Item.Pick(input);}", "", "Wrapper<Item,int> item=new(){Item=new()};return item.Read(7);");
        yield return Case("method_and_owner", "interface I<V>{V Pick(V value);int Pick(bool value);}struct Item:I<int>{public int Pick(bool other)=>0;public int Pick(int other)=>other;}static class Api<V>{public static V Read<C>(ref C item,V value)where C:I<V> =>item.Pick(value);}", "", "Item item=new();return Api<int>.Read(ref item,7);");
        yield return Case("generic_local", contract+item, "", "static int Read<T>(ref T item)where T:I=>item.Pick(7);Item item=new();return Read(ref item);");
        yield return Case("outer_generic_local", "interface I<V>{V Pick(V value);int Pick(bool value);}struct Item:I<int>{public int Pick(bool other)=>0;public int Pick(int other)=>other;}", "static V Read<C,V>(ref C item,V value)where C:I<V>{static V Local(ref C other,V input)=>other.Pick(input);return Local(ref item,value);}", "Item item=new();return Read<Item,int>(ref item,7);");
        yield return Case("diamond", contract+"interface Left:I{}interface Right:I{}interface Both:Left,Right{}"+item.Replace(":I{", ":Both{"), read.Replace("T:I", "T:Both"), "Item item=new();return Read(ref item);");
        yield return Case("derived_member", "interface Base{int Pick(byte value);}interface I:Base{int Pick(int value);int Pick(bool value);}struct Item:I{public int Pick(byte other)=>0;public int Pick(bool other)=>0;public int Pick(int other)=>7;}", "static int Read<T>(ref T item)where T:I=>item.Pick(1);", "Item item=new();return Read(ref item);");
        yield return Case("out_selection", "interface I{void Pick(out int value);void Pick(out bool value);}struct Item:I{public void Pick(out bool other){other=false;}public void Pick(out int other){other=7;}}", "static int Read<T>(ref T item)where T:I{item.Pick(out int value);return value;}", "Item item=new();return Read(ref item);");
        yield return Case("value_in", "interface I{int Pick(int value);int Pick(in int value);}struct Item:I{public int Pick(in int other)=>0;public int Pick(int other)=>7;}", "static int Read<T>(ref T item)where T:I=>item.Pick(1);", "Item item=new();return Read(ref item);");
        yield return Case("readonly", "interface I{[ReadOnlyReceiver]int Pick(int value);int Pick(bool value);}readonly struct Item:I{public int Pick(bool other)=>0;public int Pick(int other)=>other;}", "static int Read<T>(in T item)where T:I=>item.Pick(7);", "Item item=new();return Read(in item);");
        yield return Case("owned_class_out", "interface I{void Pick(Leaf value,out Leaf result);int Pick(bool value);}class Item:I{public int Pick(bool other)=>0;public void Pick(Leaf other,out Leaf output){output=other;}}", "static Leaf Read<T>(ref T item,Leaf value)where T:I{item.Pick(value,out var result);return result;}", "Item item=new();Leaf value=new(){Value=7};Leaf result=Read(ref item,value);return result.Value;", 2);
        yield return Case("borrowed_ref", "interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref int Pick(ref int value);int Pick(bool value);}readonly struct Item:I{public int Pick(bool other)=>0;public ref int Pick(ref int other)=>ref other;}", "static ref int Read<T>(in T item,ref int value)where T:I=>ref item.Pick(ref value);", "Item item=new();int value=3;Read(in item,ref value)=7;return value;");
        yield return Case("borrowed_view", "interface I<V>{[ReadOnlyReceiver][return:BorrowedFrom(\"source\")]ReadOnlySpan<V> Pick(ReadOnlySpan<V> source);int Pick(bool value);}readonly struct Item<V>:I<V>{public int Pick(bool other)=>0;public ReadOnlySpan<V> Pick(ReadOnlySpan<V> other)=>other;}", "static ReadOnlySpan<V> Read<C,V>(in C item,ReadOnlySpan<V> source)where C:I<V> =>item.Pick(source);", "Item<int> item=new();int[] values=[7];return Read<Item<int>,int>(in item,values)[0];", 1);
        yield return Case("implementation_generic", "interface I{int Read();}struct Item:I{public int Read()=>7;public T Pick<T>(T input)=>input;public int Pick(bool input)=>0;}", "", "Item item=new();int input=item.Read();return item.Pick(input);");
        yield return Case("two_implementations", contract+item+"struct Other:I{public int Pick(int value)=>value;public int Pick(bool value)=>0;}", read, "Item a=new();Other b=new();return Read(ref a)==Read(ref b)?7:0;");
        yield return Case("same_generic_interface_twice", "interface I<V>{int Pick(V value);int Pick(V value,bool flag);}struct Item:I<int>,I<bool>{public int Pick(bool value)=>0;public int Pick(int value)=>value;public int Pick(bool value,bool flag)=>0;public int Pick(int value,bool flag)=>value;}", "static int Read<C,V>(ref C item,V value)where C:I<V> =>item.Pick(value);", "Item item=new();return Read<Item,int>(ref item,7);");
        yield return Case("hidden_owner_parameter", "interface I<V>{V Pick();int Pick(bool value);}struct Item:I<int>{public int Pick(bool other)=>0;public int Pick()=>7;}struct Wrapper<C,V>where C:I<V>{public C Item;public int Read<V>(V ignored){var result=Item.Pick();return Program.Ignore(result);}}", "public static int Ignore<W>(W value)=>7;", "Wrapper<Item,int> item=new(){Item=new()};return item.Read(true);");
        yield return Case("hidden_outer_parameter", "interface I<V>{V Pick();int Pick(bool value);}struct Item:I<int>{public int Pick(bool other)=>0;public int Pick()=>7;}", "static int Ignore<W>(W value)=>7;static int Read<C,V>(ref C item)where C:I<V>{static int Local<V>(ref C other,V ignored){var result=other.Pick();return Ignore(result);}return Local(ref item,true);}", "Item item=new();return Read<Item,int>(ref item);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Contract_overloads_match_csharp_and_resources(string name, string source, int allocations)
    {
        _=name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source+Attributes));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions, f=>f.Symbol.Id<0);
        Assert.DoesNotContain(compilation.Hir.Types, t=>t.IsInterface);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row=>(string)row[0] is "named_defaults" or "borrowed_view")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0], row[1], optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_contract_overloads_execute(string name, string source, bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("interface I{int Pick(int a);int Pick(int b);}", "", "return 0;", "SHP1003")]
    [InlineData("interface I{int Pick(ref int a);int Pick(out int a);}", "", "return 0;", "SHP1003")]
    [InlineData("interface I{int Pick(int a);bool Pick(int a);}", "", "return 0;", "SHP1003")]
    [InlineData("interface I{int Pick(int a);int Pick(bool a);}struct Item:I{public int Pick(int a)=>0;}", "", "return 0;", "SHP3041")]
    [InlineData("interface I{int Pick(int a);int Pick(bool a);}struct Item:I{public int Pick(int a)=>0;private int Pick(bool a)=>0;}", "", "return 0;", "SHP3041")]
    [InlineData("interface I{int Pick(int a);int Pick(bool a);}struct Item:I{public int Pick(int a)=>0;public static int Pick(bool a)=>0;}", "", "return 0;", "SHP3041")]
    [InlineData("interface I{int Pick(int a);int Pick(bool a);}", "static int Bad<T>(ref T item)where T:I=>item.Pick(\"x\");", "return 0;", "SHP1004")]
    [InlineData("interface I{int Pick(byte a,int b);int Pick(int a,byte b);}", "static int Bad<T>(ref T item)where T:I=>item.Pick(1,1);", "return 0;", "SHP3063")]
    [InlineData("interface I{void Pick(out int a);void Pick(out bool a);}", "static void Bad<T>(ref T item)where T:I=>item.Pick(out var a);", "return 0;", "SHP3063")]
    [InlineData("interface I{int Pick(int a);[ReadOnlyReceiver]int Pick(bool a);}", "static int Bad<T>(in T item)where T:I=>item.Pick(1);", "return 0;", "SHP3006")]
    [InlineData("interface I{int Pick(Leaf a);int Pick(bool a);}", "static int Bad<T>(ref T item,Leaf value)where T:I{item.Pick(value);return value.Value;}", "return 0;", "OWN2001")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]ref int Pick(ref int value);int Pick(bool a);}", "static ref int Bad<T>(ref T item)where T:I{int value=0;return ref item.Pick(ref value);}", "return 0;", "SHP3010")]
    [InlineData("interface I{[return:BorrowedFrom(\"a\")]ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b);int Pick(bool a);}struct Item:I{public int Pick(bool a)=>0;public ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b)=>b;}", "", "return 0;", "SHP3044")]
    [InlineData("interface I{int Pick(int value);int Pick(bool value);}struct Item:I{public int Pick(bool other)=>0;public int Pick(int other)=>other;}", "static int Bad<T>(ref T item)where T:I=>item.Pick(other:7);", "return 0;", "SHP1004")]
    [InlineData("interface I{int Pick(int a);int Pick(bool a);}interface J{int Pick(char a);}", "static int Bad<T>(ref T item)where T:I,J=>item.Pick(1);", "return 0;", "SHP3042")]
    [InlineData("interface Base{int Pick(string value);}interface I:Base{int Pick(int value);int Pick(bool value);}", "static int Bad<T>(ref T item)where T:I=>item.Pick(value:\"x\");", "return 0;", "SHP1004")]
    public void Invalid_contracts_calls_and_borrows_are_rejected(string types, string methods, string body, string code)
    {
        var compilation=FrontendTests.Compile(Source(types, methods, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Constrained_rebinding_uses_signature_and_emits_direct_implementation_calls()
    {
        var compilation=FrontendTests.Compile(Source(
            "interface I{int Pick(int value);int Pick(bool value);}struct Item:I{public int Pick(bool other)=>0;public int Pick(int other)=>other;}",
            "static int Read<T>(ref T item)where T:I=>item.Pick(7);", "Item item=new();return Read(ref item);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var instance=Assert.Single(compilation.Lir!.Functions, f=>f.Symbol.TypeArguments.Count!=0);
        var target=Assert.Single(compilation.Lir.Functions, f=>f.Symbol.Container=="Item" && f.Symbol.SourceName=="Pick" && f.Symbol.Parameters[1].Type==TypeSymbol.Int);
        var call=Assert.Single(instance.Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>());
        Assert.Same(target.Symbol, call.Function);
        Assert.DoesNotContain(compilation.Lir.Functions, f=>f.Symbol.Id<0 || f.Symbol.Container=="<constraint>");
        compilation.EmitLlvm();
    }
}
