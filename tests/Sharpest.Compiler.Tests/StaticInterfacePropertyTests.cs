using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticInterfacePropertyTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.Property)]public sealed class ReadOnlyReceiverAttribute:System.Attribute{}[System.AttributeUsage(System.AttributeTargets.ReturnValue|System.AttributeTargets.Property)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Scalar = "interface I{static abstract int Value{get;}}struct Item:I{public static int Value=>7;}";
    private const string Reader = "interface I{static abstract Func<int,int> Read{get;}}struct Item:I{public static Func<int,int> Read=>static value=>value;}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        const string read = "static int Read<C>()where C:I=>C.Value;";
        yield return Case("scalar", Scalar, read, "return Read<Item>();");
        yield return Case("get_block", "interface I{static abstract int Value{get;}}struct Item:I{public static int Value{get{return 7;}}}", read, "return Read<Item>();");
        yield return Case("class_implementation", "interface I{static abstract int Value{get;}}class Item:I{public static int Value=>7;}", read, "return Read<Item>();");
        yield return Case("owned", "interface I{static abstract Leaf Value{get;}}struct Item:I{public static Leaf Value=>new(){Value=7};}", "static Leaf Read<C>()where C:I=>C.Value;", "Leaf value=Read<Item>();return value.Value;", 1);
        yield return Case("owned_array", "interface I{static abstract int[] Value{get;}}struct Item:I{public static int[] Value=>new[]{7};}", "static int[] Read<C>()where C:I=>C.Value;", "int[] values=Read<Item>();return values[0];", 1);
        yield return Case("self_factory", "interface I<T>{static abstract T Default{get;}}class Item:I<Item>{public int Value;public static Item Default=>new(){Value=7};}", "static T Make<T>()where T:I<T> =>T.Default;", "Item value=Make<Item>();return value.Value;", 1);
        yield return Case("generic_contract", "interface I<T>{static abstract T Value{get;}}struct Item:I<int>{public static int Value=>7;}", "static V Read<C,V>()where C:I<V> =>C.Value;", "return Read<Item,int>();");
        yield return Case("generic_implementation", "interface I<T>{static abstract T Value{get;}}struct Item<T>:I<T>where T:unmanaged{public static T Value=>default;}", "static V Read<C,V>()where C:I<V> =>C.Value;", "return Read<Item<int>,int>()+7;");
        yield return Case("inheritance", Scalar.Replace("struct Item:I", "interface J:I{}struct Item:J"), "static int Read<C>()where C:J=>C.Value;", "return Read<Item>();");
        yield return Case("diamond", Scalar.Replace("struct Item:I", "interface A:I{}interface B:I{}interface J:A,B{}struct Item:J"), "static int Read<C>()where C:J=>C.Value;", "return Read<Item>();");
        yield return Case("derived_hiding", Scalar.Replace("struct Item:I", "interface J:I{new static abstract int Value{get;}}struct Item:J"), "static int Read<C>()where C:J=>C.Value;", "return Read<Item>();");
        yield return Case("holder", Scalar + "struct Holder<C>where C:I{public int Read<V>(V ignored)=>C.Value;}", "", "Holder<Item> holder=new();return holder.Read(0);");
        yield return Case("holder_delegate", Reader + "struct Holder<C>where C:I{public Func<int,int> Get<V>()=>C.Read;}", "", "Holder<Item> holder=new();var read=holder.Get<bool>();return read(7);");
        yield return Case("local", Scalar, "static int Read<C>()where C:I{static int Local()=>C.Value;return Local();}", "return Read<Item>();");
        yield return Case("generic_local", Scalar, "static int Read<C>()where C:I{static int Local<V>(V ignored)=>C.Value;return Local(false);}", "return Read<Item>();");
        yield return Case("delegate_value", Reader, "static Func<int,int> Get<C>()where C:I=>C.Read;", "var read=Get<Item>();return read(7);");
        yield return Case("delegate_direct", Reader, "static int Read<C>(int value)where C:I=>C.Read(value);", "return Read<Item>(7);");
        yield return Case("delegate_invoke", Reader, "static int Read<C>(int value)where C:I=>C.Read.Invoke(value);", "return Read<Item>(7);");
        yield return Case("delegate_parenthesized", Reader, "static int Read<C>(int value)where C:I=>(C.Read).Invoke(value);", "return Read<Item>(7);");
        yield return Case("delegate_optional", "delegate int Callback(int value=7);interface I{static abstract Callback Read{get;}}struct Item:I{public static Callback Read=>static input=>input;}", "static int Read<C>()where C:I=>C.Read();", "return Read<Item>();");
        yield return Case("generic_delegate_owned", "interface I<T>{static abstract Func<T,T> Read{get;}}struct Item<T>:I<T>{public static Func<T,T> Read=>static input=>input;}", "static V Read<C,V>(V value)where C:I<V> =>C.Read(value);", "Leaf value=Read<Item<Leaf>,Leaf>(new(){Value=7});return value.Value;", 1);
        yield return Case("delegate_ref_result", "[return:BorrowedFrom(\"value\")]delegate ref T Getter<T>(ref T value);interface I<T>{static abstract Getter<T> Get{get;}}struct Item<T>:I<T>{public static Getter<T> Get=>Identity;public static ref T Identity(ref T value)=>ref value;}", "static ref V Read<C,V>(ref V value)where C:I<V> =>ref C.Get(ref value);", "int value=3;Read<Item<int>,int>(ref value)=7;return value;");
        yield return Case("delegate_view_result", "[return:BorrowedFrom(\"input\")]delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<T> input);interface I<T>{static abstract View<T> Get{get;}}struct Item<T>:I<T>{public static View<T> Get=>Identity;public static ReadOnlySpan<T> Identity(ReadOnlySpan<T> source)=>source;}", "static ReadOnlySpan<V> Read<C,V>(ReadOnlySpan<V> values)where C:I<V> =>C.Get(values);", "int[] values={7};return Read<Item<int>,int>(values)[0];", 1);
        yield return Case("static_view", "interface I{[BorrowedFrom]static abstract ReadOnlySpan<int> Value{get;}}struct Item:I{public static ReadOnlySpan<int> Value=>ReadOnlySpan<int>.Empty;}", "static ReadOnlySpan<int> Read<C>()where C:I=>C.Value;", "return Read<Item>().Length+7;");
        yield return Case("static_aggregate", "readonly ref struct View{public readonly ReadOnlySpan<int> Data;public View(ReadOnlySpan<int> data){Data=data;}}interface I{[BorrowedFrom]static abstract View Value{get;}}struct Item:I{public static View Value=>new(ReadOnlySpan<int>.Empty);}", "static View Read<C>()where C:I=>C.Value;", "View value=Read<Item>();return value.Data.Length+7;");
        yield return Case("shadowed_constant", "class C{public const int Value=0;}" + Scalar, read, "return Read<Item>();");
        yield return Case("shadowed_delegate", "class C{public static Func<int,int> Read=>static value=>0;}" + Reader, "static int Read<C>(int value)where C:I=>C.Read(value);", "return Read<Item>(7);");
        yield return Case("separate_reads", "interface I{static abstract Leaf Value{get;}}struct Item:I{public static Leaf Value=>new(){Value=3};}", "static Leaf Read<C>()where C:I=>C.Value;", "Leaf first=Read<Item>();Leaf second=Read<Item>();first.Value=4;return first.Value+second.Value;", 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Static_getters_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.IsInterface);
        Assert.DoesNotContain(compilation.Hir.Functions, function => function.Symbol.Id < 0);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{public int Value=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{public int Value{get;}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{private static int Value=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{public static bool Value=>true;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{public static int Value()=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;}}struct Item:I{public const int Value=7;}", "SHP3041")]
    [InlineData("interface I{static int Value{get;}}", "SHP3040")]
    [InlineData("interface I{static virtual int Value=>7;}", "SHP0002")]
    [InlineData("interface I{static abstract int Value=>7;}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get=>7;}}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get;private set;}}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get;init;}}", "SHP0002")]
    [InlineData("interface I{static abstract int this[int index]{get;}}", "SHP0002")]
    [InlineData("interface I{[ReadOnlyReceiver]static abstract int Value{get;}}", "SHP0002")]
    [InlineData("interface I{static abstract ReadOnlySpan<int> Value{get;}}", "SHP3040")]
    [InlineData("interface I{[BorrowedFrom(\"this\")]static abstract ReadOnlySpan<int> Value{get;}}", "SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom]static abstract ReadOnlySpan<int> Value{get;}}", "SHP3043")]
    [InlineData("interface I{[BorrowedFrom]static abstract ReadOnlySpan<int> Value{get;}}struct Item:I{public static ReadOnlySpan<int> Value{get{int[] values={7};return values;}}}", "SHP3010")]
    [InlineData("interface I{[BorrowedFrom]static abstract ref int Value{get;}}struct Item:I{public static ref int Value{get{int value=7;return ref value;}}}", "SHP3010")]
    public void Invalid_declarations_and_implementations_are_rejected(string types, string code) =>
        Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData(Scalar, "", "return I.Value;", "SHP3040")]
    [InlineData(Reader, "", "return I.Read(7);", "SHP3040")]
    [InlineData(Reader, "", "Func<int,int> read=I.Read;return read(7);", "SHP3040")]
    [InlineData("class C{public const int Value=7;}", "static int Bad<C>()=>C.Value;", "return 0;", "SHP3038")]
    [InlineData("interface I{int Value{get;}}", "static int Bad<C>()where C:I=>C.Value;", "return 0;", "SHP3038")]
    [InlineData("interface I{static abstract int Value{get;}}interface J{static abstract int Value{get;}}", "static int Bad<C>()where C:I,J=>C.Value;", "return 0;", "SHP3042")]
    [InlineData("interface I{static abstract int Value{get;}}interface J{static abstract int Value();}", "static int Bad<C>()where C:I,J=>C.Value;", "return 0;", "SHP3042")]
    [InlineData(Scalar, "static int Bad<C>()where C:I=>C.Value();", "return 0;", "SHP1004")]
    [InlineData(Scalar, "static int Bad<C>()where C:I=>C.Value<int>;", "return 0;", "SHP1004")]
    [InlineData(Scalar, "static int Bad<C>()where C:I{C.Value=7;return 0;}", "return 0;", "SHP3004")]
    [InlineData(Scalar, "static int Bad<C>()where C:I{ref int value=ref C.Value;return value;}", "return 0;", "SHP3008")]
    [InlineData("interface I{static abstract Leaf Value{get;}}", "static int Bad<C>()where C:I{Leaf first=C.Value;Leaf second=first;return first.Value;}", "return 0;", "OWN2001")]
    public void Invalid_calls_and_open_templates_are_rejected(string types, string methods, string body, string code) =>
        Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Direct_and_constraint_reads_reuse_the_implementation()
    {
        var compilation = FrontendTests.Compile(Source(Scalar, "static int Read<C>()where C:I=>C.Value;", "return Read<Item>()+Item.Value==14?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var getter = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "Item" && function.Symbol.Name == "<get_Value>");
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, getter.Symbol)));
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Container == "I");
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned" or "delegate_direct" or "static_view")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
