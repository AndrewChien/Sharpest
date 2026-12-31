using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticInterfaceMethodTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Identity = "interface I{static abstract T Echo<T>(T value);}struct Item:I{public static U Echo<U>(U input)=>input;}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        const string read = "interface I{static abstract int Read(int value);}struct Item:I{public static int Read(int input)=>input;}";
        const string forward = "static V Read<C,V>(V value)where C:I=>C.Echo(value);";
        yield return Case("scalar", read, "static int Read<C>(int value)where C:I=>C.Read(value);", "return Read<Item>(7);");
        yield return Case("shadowed_delegate_property", "class C{public static Func<int,int> Read=>static value=>0;}" + read, "static int Read<C>(int value)where C:I=>C.Read(value);", "return Read<Item>(7);");
        yield return Case("generic", Identity, forward, "return Read<Item,int>(7);");
        yield return Case("explicit", Identity, "static V Read<C,V>(V value)where C:I=>C.Echo<V>(value);", "return Read<Item,int>(7);");
        yield return Case("owned", Identity, forward, "Leaf result=Read<Item,Leaf>(new(){Value=7});return result.Value;", 1);
        yield return Case("class_factory", "interface IFactory<T>{static abstract T Create(int value);}class Item:IFactory<Item>{public int Value;public static Item Create(int input)=>new(){Value=input};}", "static T Make<T>(int value)where T:IFactory<T> =>T.Create(value);", "Item item=Make<Item>(7);return item.Value;", 1);
        yield return Case("struct_factory", "interface IFactory<T>{static abstract T Create(int value);}struct Item:IFactory<Item>{public int Value;public static Item Create(int input)=>new(){Value=input};}", "static T Make<T>(int value)where T:IFactory<T> =>T.Create(value);", "Item item=Make<Item>(7);return item.Value;");
        yield return Case("generic_owner", "interface I<A>{static abstract U Echo<U>(A ignored,U value);}struct Item<A>:I<A>{public static V Echo<V>(A ignored,V input)=>input;}", "static V Read<C,A,V>(A ignored,V value)where C:I<A> =>C.Echo(ignored,value);", "return Read<Item<bool>,bool,int>(true,7);");
        yield return Case("unmanaged", "interface I{static abstract T Echo<T>(T value)where T:unmanaged;}struct Item:I{public static U Echo<U>(U input)where U:unmanaged{U copy=input;return copy;}}", "static V Read<C,V>(V value)where C:I where V:unmanaged=>C.Echo(value);", "return Read<Item,int>(7);");
        yield return Case("nominal_constraint", "interface ITag<A>{}struct Tag:ITag<int>{}interface I<A>{static abstract int Read<T>(T value)where T:ITag<A>;}struct Item<A>:I<A>{public static int Read<U>(U input)where U:ITag<A> =>7;}", "static int Read<C,A,V>(V value)where C:I<A> where V:ITag<A> =>C.Read(value);", "return Read<Item<int>,int,Tag>(new Tag());");
        yield return Case("inheritance", "interface IBase{static abstract int Read();}interface I:IBase{}struct Item:I{public static int Read()=>7;}", "static int Read<C>()where C:I=>C.Read();", "return Read<Item>();");
        yield return Case("diamond", "interface IBase{static abstract int Read();}interface ILeft:IBase{}interface IRight:IBase{}interface I:ILeft,IRight{}struct Item:I{public static int Read()=>7;}", "static int Read<C>()where C:I=>C.Read();", "return Read<Item>();");
        yield return Case("named_defaults", "interface I{static abstract int Read(int first=3,int second=4);}struct Item:I{public static int Read(int left=30,int right=40)=>left+right;}", "static int Read<C>()where C:I=>C.Read(second:4);", "return Read<Item>();");
        yield return Case("generic_default", "interface I{static abstract T Read<T>(T value=default)where T:unmanaged;}struct Item:I{public static U Read<U>(U input=default)where U:unmanaged=>input;}", "static int Read<C>()where C:I=>C.Read<int>()+7;", "return Read<Item>();");
        yield return Case("overloads", "interface I{static abstract int Read(int value);static abstract int Read(bool value);}struct Item:I{public static int Read(bool input)=>0;public static int Read(int input)=>input;}", "static int Read<C>()where C:I=>C.Read(7);", "return Read<Item>();");
        yield return Case("generic_overloads", "interface I{static abstract T Echo<T>(T value);static abstract int Echo(int value);}struct Item:I{public static int Echo(int input)=>0;public static U Echo<U>(U input)=>input;}", forward, "return Read<Item,int>(7);");
        yield return Case("extra_overload", "interface I{static abstract int Read(byte value);}struct Item:I{public static int Read(int input)=>0;public static int Read(byte input)=>7;}", "static int Read<C>()where C:I=>C.Read(1);", "return Read<Item>();");
        yield return Case("static_instance_groups", "interface I{static abstract int Read(int value);int Read(bool value);}struct Item:I{public int Read(bool input)=>0;public static int Read(int input)=>input;}", "static int Read<C>()where C:I=>C.Read(7);", "return Read<Item>();");
        yield return Case("instance_static_groups", "interface I{static abstract int Read(int value);int Read(bool value);}struct Item:I{public int Read(bool input)=>7;public static int Read(int input)=>0;}", "static int Read<C>(ref C item)where C:I=>item.Read(true);", "Item item=new();return Read(ref item);");
        yield return Case("out_owned", "interface I{static abstract void Put<T>(T value,out T result);}struct Item:I{public static void Put<U>(U input,out U output){output=input;}}", "static V Read<C,V>(V value)where C:I{C.Put(value,out var result);return result;}", "Leaf result=Read<Item,Leaf>(new(){Value=7});return result.Value;", 1);
        yield return Case("ref_return", "interface I{[return:BorrowedFrom(\"value\")]static abstract ref T Get<T>(ref T value);}struct Item:I{public static ref U Get<U>(ref U input)=>ref input;}", "static ref V Read<C,V>(ref V value)where C:I=>ref C.Get(ref value);", "int value=3;Read<Item,int>(ref value)=7;return value;");
        yield return Case("view_return", "interface I{[return:BorrowedFrom(\"values\")]static abstract ReadOnlySpan<T> View<T>(ReadOnlySpan<T> values);}struct Item:I{public static ReadOnlySpan<U> View<U>(ReadOnlySpan<U> input)=>input;}", "static ReadOnlySpan<V> Read<C,V>(ReadOnlySpan<V> values)where C:I=>C.View(values);", "int[] values={7};return Read<Item,int>(values)[0];", 1);
        yield return Case("element_ref", "interface I{[return:BorrowedFrom(\"values\")]static abstract ref readonly T First<T>(ReadOnlySpan<T> values);}struct Item:I{public static ref readonly U First<U>(ReadOnlySpan<U> input)=>ref input[0];}", "static ref readonly V Read<C,V>(ReadOnlySpan<V> values)where C:I=>ref C.First(values);", "int[] values={7};return Read<Item,int>(values);", 1);
        yield return Case("local", Identity, "static V Read<C,V>(V value)where C:I{static V Local(V input)=>C.Echo(input);return Local(value);}", "return Read<Item,int>(7);");
        yield return Case("holder", Identity + "struct Holder<C>where C:I{public V Read<V>(V value)=>C.Echo(value);}", "", "Holder<Item> holder=new();return holder.Read(7);");
        yield return Case("holder_group", Identity + "struct Holder<C>where C:I{public Func<V,V> Get<V>()=>C.Echo;}", "", "Holder<Item> holder=new();var read=holder.Get<int>();return read(7);");
        yield return Case("generic_local", Identity, "static V Read<C,V>(V value)where C:I{static U Local<U>(U input)=>C.Echo(input);return Local(value);}", "return Read<Item,int>(7);");
        yield return Case("method_group", read, "static Func<int,int> Get<C>()where C:I=>C.Read;", "var read=Get<Item>();return read(7);");
        yield return Case("generic_group", Identity, "static Func<int,int> Get<C>()where C:I=>C.Echo;", "var read=Get<Item>();return read(7);");
        yield return Case("explicit_group", Identity, "static Func<int,int> Get<C>()where C:I=>C.Echo<int>;", "var read=Get<Item>();return read(7);");
        yield return Case("overloaded_group", "interface I{static abstract int Read(int value);static abstract bool Read(bool value);}struct Item:I{public static bool Read(bool input)=>input;public static int Read(int input)=>input;}", "static Func<int,int> Get<C>()where C:I=>C.Read;", "var read=Get<Item>();return read(7);");
        yield return Case("group_target_frozen", "interface I{static abstract T Read<T>(T value);}struct Item:I{public static int Read(int input)=>0;public static U Read<U>(U input)=>input;}", "static Func<int,int> Get<C>()where C:I=>C.Read;", "var read=Get<Item>();return read(7);");
        yield return Case("borrowed_group", "interface I{[return:BorrowedFrom(\"value\")]static abstract ref T Get<T>(ref T value);}struct Item:I{public static ref U Get<U>(ref U input)=>ref input;}[return:BorrowedFrom(\"value\")]delegate ref T Getter<T>(ref T value);", "static Getter<V> Get<C,V>()where C:I=>C.Get<V>;", "var get=Get<Item,int>();int value=3;get(ref value)=7;return value;");
        yield return Case("evaluation_order", "interface I{static abstract int Read(int first,int second);}struct Item:I{public static int Read(int a,int b)=>a+b;}", "static int Read<C>(ref int trace)where C:I=>C.Read(second:Mark(ref trace,1,4),first:Mark(ref trace,2,3));static int Mark(ref int trace,int tag,int value){trace=trace*10+tag;return value;}", "int trace=0;int result=Read<Item>(ref trace);return trace==12?result:0;");
        yield return Case("two_implementations", read + "struct Other:I{public static int Read(int input)=>input;}", "static int Read<C>(int value)where C:I=>C.Read(value);", "return Read<Item>(3)+Read<Other>(4);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Static_contracts_match_csharp_and_resources(string name, string source, int allocations)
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
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("interface I{static abstract int Read();}struct Item:I{}", "SHP3041")]
    [InlineData("interface I{static abstract int Read();}struct Item:I{public int Read()=>7;}", "SHP3041")]
    [InlineData("interface I{int Read();}struct Item:I{public static int Read()=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Read();}struct Item:I{private static int Read()=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Read(int value);}struct Item:I{public static int Read(bool input)=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract T Echo<T>(T value);}struct Item:I{public static U Echo<U>(U input)where U:unmanaged=>input;}", "SHP3041")]
    [InlineData("interface I{static int Read();}", "SHP3040")]
    [InlineData("interface I{static virtual int Read()=>7;}", "SHP0002")]
    [InlineData("interface I{[ReadOnlyReceiver]static abstract int Read();}", "SHP0002")]
    [InlineData("interface I{static abstract ref int Read(ref int value);}", "SHP3040")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\")]static abstract ref int Read(ref int value);}", "SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"a\")]static abstract ref T Read<T>(ref T a,ref T b);}struct Item:I{public static ref U Read<U>(ref U first,ref U second)=>ref second;}", "SHP3044")]
    public void Invalid_declarations_and_implementations_are_rejected(string types, string code) =>
        Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("interface I{static abstract int Read();}", "", "return I.Read();", "SHP3040")]
    [InlineData("interface I{static abstract int Read(int value);}", "", "Func<int,int> read=I.Read;return 0;", "SHP3040")]
    [InlineData("interface I{int Read();}", "static int Bad<C>()where C:I=>C.Read();", "return 0;", "SHP3038")]
    [InlineData("class C{public static int Read()=>7;}", "static int Bad<C>()=>C.Read();", "return 0;", "SHP3038")]
    [InlineData("class C{public static int Read(int value)=>value;}", "static Func<int,int> Bad<C>()=>C.Read;", "return 0;", "SHP3038")]
    [InlineData("class C{public static Func<int,int> Read=>static value=>value;}", "static int Bad<C>()=>C.Read(7);", "return 0;", "SHP3038")]
    [InlineData("interface I{static abstract int Read();}interface J{static abstract int Read();}", "static int Bad<C>()where C:I,J=>C.Read();", "return 0;", "SHP3042")]
    [InlineData("interface I{static abstract T Echo<T>(T value)where T:unmanaged;}", "static V Bad<C,V>(V value)where C:I=>C.Echo(value);", "return 0;", "SHP3038")]
    [InlineData("interface I{static abstract T Echo<T>(T value);}", "static V Bad<C,V>(V value)where C:I{V saved=C.Echo(value);return value;}", "return 0;", "OWN2001")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]static abstract ref T Get<T>(ref T value);}", "static ref int Bad<C>()where C:I{int value=7;return ref C.Get(ref value);}", "return 0;", "SHP3010")]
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
    public void Abstract_main_is_not_an_entry_point_or_emitted_body()
    {
        var compilation = FrontendTests.Compile(Source("interface I{static abstract int Main();static abstract T Read<T>();}", "", "return 7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Container == "I");
        compilation.EmitLlvm();
        var missing = FrontendTests.Compile("interface I{static abstract int Main();}");
        Assert.False(missing.Success);
        Assert.Contains(missing.Diagnostics, diagnostic => diagnostic.Code == "SHP1001");
    }

    [Fact]
    public void Direct_and_constraint_calls_reuse_the_same_static_instance()
    {
        var compilation = FrontendTests.Compile(Source(Identity, "static V Read<C,V>(V value)where C:I=>C.Echo(value);",
            "return Item.Echo(3)+Read<Item,int>(4);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var target = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "Item" &&
            function.Symbol.TypeArguments.SequenceEqual(new[] { TypeSymbol.Int }));
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, target.Symbol)));
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "class_factory" or "ref_return" or "generic_group" or "extra_overload")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_static_contracts_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
