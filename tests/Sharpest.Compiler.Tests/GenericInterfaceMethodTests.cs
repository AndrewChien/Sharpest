using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericInterfaceMethodTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Identity = "interface I{T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input)=>input;}";
    private const string Forward = "static V Read<C,V>(ref C item,V value)where C:I=>item.Echo(value);";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("inferred", Identity, Forward, "Item item=new();return Read(ref item,7);");
        yield return Case("explicit", Identity, "static V Read<C,V>(ref C item,V value)where C:I=>item.Echo<V>(value);", "Item item=new();return Read(ref item,7);");
        yield return Case("direct", Identity, "", "Item item=new();return item.Echo(7);");
        yield return Case("owned", Identity, Forward, "Item item=new();Leaf result=Read(ref item,new Leaf{Value=7});return result.Value;", 1);
        yield return Case("class_receiver", "interface I{T Echo<T>(T value);}class Item:I{public U Echo<U>(U input)=>input;}", Forward, "Item item=new();return Read(ref item,7);", 1);
        yield return Case("readonly", "interface I{[ReadOnlyReceiver]T Echo<T>(T value);}readonly struct Item:I{public U Echo<U>(U input)=>input;}", "static V Read<C,V>(in C item,V value)where C:I=>item.Echo(value);", "Item item=new();return Read(in item,7);");
        yield return Case("unmanaged", "interface I{T Echo<T>(T value)where T:unmanaged;}struct Item:I{public U Echo<U>(U input)where U:unmanaged{U copy=input;return copy;}}", "static V Read<C,V>(ref C item,V value)where C:I where V:unmanaged=>item.Echo(value);", "Item item=new();return Read(ref item,7);");
        yield return Case("class_constraint", "interface I{T Echo<T>(T value)where T:class;}struct Item:I{public U Echo<U>(U input)where U:class=>input;}", "static V Read<C,V>(ref C item,V value)where C:I where V:class=>item.Echo(value);", "Item item=new();Leaf result=Read(ref item,new Leaf{Value=7});return result.Value;", 1);
        yield return Case("struct_constraint", "interface I{T Echo<T>(T value)where T:struct;}struct Item:I{public U Echo<U>(U input)where U:struct=>input;}", "static V Read<C,V>(ref C item,V value)where C:I where V:struct=>item.Echo(value);", "Item item=new();return Read(ref item,7);");
        yield return Case("generic_owner", "interface I<A>{B Echo<B>(A ignored,B value);}struct Item<A>:I<A>{public V Echo<V>(A ignored,V input)=>input;}", "static V Read<C,A,V>(ref C item,A ignored,V value)where C:I<A> =>item.Echo(ignored,value);", "Item<bool> item=new();return Read<Item<bool>,bool,int>(ref item,true,7);");
        yield return Case("owner_method_shadow", "interface I<T>{T Echo<T>(T value);}struct Item<A>:I<A>{public U Echo<U>(U input)=>input;}", "static V Read<C,A,V>(ref C item,V value)where C:I<A> =>item.Echo(value);", "Item<bool> item=new();return Read<Item<bool>,bool,int>(ref item,7);");
        yield return Case("two_parameters", "interface I{R Echo<T,R>(T ignored,R value);}struct Item:I{public B Echo<A,B>(A ignored,B input)=>input;}", "static V Read<C,V>(ref C item,V value)where C:I=>item.Echo(true,value);", "Item item=new();return Read(ref item,7);");
        yield return Case("inheritance", "interface IBase{T Echo<T>(T value);}interface I:IBase{}struct Item:I{public U Echo<U>(U input)=>input;}", Forward, "Item item=new();return Read(ref item,7);");
        yield return Case("diamond", "interface IBase{T Echo<T>(T value);}interface ILeft:IBase{}interface IRight:IBase{}interface I:ILeft,IRight{}struct Item:I{public U Echo<U>(U input)=>input;}", Forward, "Item item=new();return Read(ref item,7);");
        yield return Case("overload_template", "interface I{int Echo(int value);T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input)=>input;public int Echo(int input)=>0;}", Forward, "Item item=new();return Read(ref item,7);");
        yield return Case("overload_nongeneric", "interface I{int Echo(int value);T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input)=>input;public int Echo(int input)=>7;}", "static int Read<C>(ref C item)where C:I=>item.Echo(0);", "Item item=new();return Read(ref item);");
        yield return Case("implementation_extra_overload", "interface I{int Count<T>(T value);}struct Item:I{public int Count<T>(T input)=>7;public int Count<T>(T[] input)=>0;}", "static int Read<C,V>(ref C item,V[] values)where C:I=>item.Count(values);", "Item item=new();int[] values={3};return Read(ref item,values);", 1);
        yield return Case("generic_overloads", "interface I{T Echo<T>(T value);T Echo<T>(T value,bool ignored);}struct Item:I{public U Echo<U>(U input,bool ignored)=>input;public U Echo<U>(U input)=>input;}", "static V Read<C,V>(ref C item,V value)where C:I=>item.Echo(value,true);", "Item item=new();return Read(ref item,7);");
        yield return Case("named_defaults", "interface I{T Echo<T>(T value,int extra=3)where T:unmanaged;}struct Item:I{public U Echo<U>(U input,int ignored=0)where U:unmanaged=>ignored==3?input:default;}", "static V Read<C,V>(ref C item,V value)where C:I where V:unmanaged=>item.Echo(value:value);", "Item item=new();return Read(ref item,7);");
        yield return Case("generic_default", "interface I{T Echo<T>(T value=default)where T:unmanaged;}struct Item:I{public U Echo<U>(U input=default)where U:unmanaged=>input;}", "static int Read<C>(ref C item)where C:I=>item.Echo<int>()+7;", "Item item=new();return Read(ref item);");
        yield return Case("return_only", "interface I{T Create<T>()where T:unmanaged;}struct Item:I{public U Create<U>()where U:unmanaged=>default;}", "static int Read<C>(ref C item)where C:I=>item.Create<int>()+7;", "Item item=new();return Read(ref item);");
        yield return Case("out", "interface I{void Put<T>(T value,out T result);}struct Item:I{public void Put<U>(U input,out U output){output=input;}}", "static V Read<C,V>(ref C item,V value)where C:I{item.Put(value,out var result);return result;}", "Item item=new();Leaf result=Read(ref item,new Leaf{Value=7});return result.Value;", 1);
        yield return Case("ref_return", "interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref T Get<T>(ref T value);}readonly struct Item:I{public ref U Get<U>(ref U input)=>ref input;}", "static ref V Read<C,V>(in C item,ref V value)where C:I=>ref item.Get(ref value);", "Item item=new();int value=3;Read(in item,ref value)=7;return value;");
        yield return Case("view_return", "interface I{[return:BorrowedFrom(\"values\")]ReadOnlySpan<T> View<T>(ReadOnlySpan<T> values);}struct Item:I{public ReadOnlySpan<U> View<U>(ReadOnlySpan<U> input)=>input;}", "static ReadOnlySpan<V> Read<C,V>(ref C item,ReadOnlySpan<V> values)where C:I=>item.View(values);", "Item item=new();int[] values={7};return Read<Item,int>(ref item,values)[0];", 1);
        yield return Case("element_ref", "interface I{[return:BorrowedFrom(\"values\")]ref readonly T First<T>(ReadOnlySpan<T> values);}struct Item:I{public ref readonly U First<U>(ReadOnlySpan<U> input)=>ref input[0];}", "static ref readonly V Read<C,V>(ref C item,ReadOnlySpan<V> values)where C:I=>ref item.First(values);", "Item item=new();int[] values={7};return Read<Item,int>(ref item,values);", 1);
        yield return Case("local_function", Identity, "static V Read<C,V>(ref C item,V value)where C:I{static V Local(ref C other,V input)=>other.Echo(input);return Local(ref item,value);}", "Item item=new();return Read(ref item,7);");
        yield return Case("generic_holder", Identity + "struct Holder<C>where C:I{public C Item;public V Read<V>(V value)=>Item.Echo(value);}", "", "Holder<Item> holder=new(){Item=new()};return holder.Read(7);");
        yield return Case("interface_constraint", "interface ITag{int Value();}struct Tag:ITag{public int Value()=>7;}interface I{int Echo<T>(ref T value)where T:ITag;}struct Item:I{public int Echo<U>(ref U input)where U:ITag=>input.Value();}", "static int Read<C,V>(ref C item,ref V value)where C:I where V:ITag=>item.Echo(ref value);", "Item item=new();Tag value=new();return Read(ref item,ref value);");
        yield return Case("tuple", "interface I{(T,int) Echo<T>((T,int) value);}struct Item:I{public (U,int) Echo<U>((U,int) input)=>input;}", "static (V,int) Read<C,V>(ref C item,(V,int) value)where C:I=>item.Echo(value);", "Item item=new();var result=Read(ref item,(3,4));return result.Item1+result.Item2;");
        yield return Case("multiple_instances", Identity, Forward, "Item item=new();return Read(ref item,true)?Read(ref item,7):0;");
        yield return Case("two_implementations", Identity + "struct Other:I{public U Echo<U>(U input)=>input;}", Forward, "Item first=new();Other second=new();return Read(ref first,3)+Read(ref second,4);");
        yield return Case("reordered_constraints", "interface IA{}interface IB{}struct Tag:IA,IB{}interface I{int Echo<T>(T value)where T:IA,IB;}struct Item:I{public int Echo<U>(U input)where U:IB,IA=>7;}", "static int Read<C,V>(ref C item,V value)where C:I where V:IA,IB=>item.Echo(value);", "Item item=new();return Read(ref item,new Tag());");
        yield return Case("nominal_constraint", "interface ITag<A>{}struct Tag:ITag<int>{}interface I<A>{int Echo<T>(T value)where T:ITag<A>;}struct Item<A>:I<A>{public int Echo<U>(U input)where U:ITag<A> =>7;}", "static int Read<C,A,V>(ref C item,V value)where C:I<A> where V:ITag<A> =>item.Echo(value);", "Item<int> item=new();return Read<Item<int>,int,Tag>(ref item,new Tag());");
        yield return Case("owner_default", "interface I<A>where A:unmanaged{int Echo<T>(T value,A extra=default);}struct Item<A>:I<A>where A:unmanaged{public int Echo<U>(U input,A ignored=default)=>7;}", "static int Read<C,A,V>(ref C item,V value)where C:I<A> where A:unmanaged=>item.Echo(value);", "Item<int> item=new();return Read<Item<int>,int,bool>(ref item,true);");
        yield return Case("recursive_constraint", "interface ITag<T>{}struct Tag:ITag<Tag>{}interface I{int Echo<T>(T value)where T:ITag<T>;}struct Item:I{public int Echo<U>(U input)where U:ITag<U> =>7;}", "static int Read<C,V>(ref C item,V value)where C:I where V:ITag<V> =>item.Echo(value);", "Item item=new();return Read(ref item,new Tag());");
        yield return Case("receiver_ref", "interface I<A>{[ReadOnlyReceiver][return:BorrowedFrom(\"this\")]ref readonly A Get<T>(T ignored);}class Item<A>:I<A>{public A Value;[ReadOnlyReceiver]public ref readonly A Get<U>(U ignored)=>ref Value;}", "static ref readonly A Read<C,A>(in C item)where C:I<A> =>ref item.Get(0);", "Item<Leaf> item=new(){Value=new(){Value=7}};return Read<Item<Leaf>,Leaf>(in item).Value;", 2);
        yield return Case("evaluation_order", Identity, "static int Read<C>(ref C item,ref int trace)where C:I=>Select(ref item,ref trace).Echo(Mark(ref trace));static ref C Select<C>(ref C item,ref int trace)where C:I{trace=trace*10+1;return ref item;}static int Mark(ref int trace){trace=trace*10+2;return 7;}", "Item item=new();int trace=0;int result=Read(ref item,ref trace);return trace==12?result:0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Generic_contracts_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Id < 0);
        Assert.DoesNotContain(compilation.Hir.Types, type => type.IsInterface);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{public int Echo(int value)=>value;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{private U Echo<U>(U input)=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{public static U Echo<U>(U input)=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input)where U:unmanaged=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value)where T:unmanaged;}struct Item:I{public U Echo<U>(U input)=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value)where T:struct;}struct Item:I{public U Echo<U>(U input)where U:unmanaged=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value);T Echo<U>(U value);}", "SHP1003")]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input){U saved=input;return input;}}", "OWN2001")]
    [InlineData("interface I{[ReadOnlyReceiver]T Echo<T>(T value);}struct Item:I{public U Echo<U>(U input)=>input;}", "SHP3041")]
    [InlineData("interface I{ref T Echo<T>(ref T value);}", "SHP3040")]
    [InlineData("interface I{[return:BorrowedFrom(\"first\")]ref T Echo<T>(ref T first,ref T second);}struct Item:I{public ref U Echo<U>(ref U a,ref U b)=>ref b;}", "SHP3044")]
    [InlineData("interface ITag{}interface I{T Echo<T>(T value)where T:ITag;}struct Item:I{public U Echo<U>(U input)=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(ref T value);}struct Item:I{public U Echo<U>(in U input)=>input;}", "SHP3041")]
    [InlineData("interface I{T Echo<T>(T value);}struct Item:I{public int Echo<U>(U input)=>7;}", "SHP3041")]
    public void Invalid_declarations_and_unused_implementations_are_rejected(string types, string code) =>
        Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("static V Bad<C,V>(ref C item,V value)where C:I{V saved=item.Echo(value);return value;}", "OWN2001")]
    [InlineData("static int Bad<C>(in C item)where C:I=>item.Echo(7);", "SHP3006")]
    [InlineData("static int Bad<C>(ref C item)where C:I=>item.Echo();", "SHP1004")]
    public void Unused_callers_retain_template_safety(string method, string code) => Reject(Source(Identity, method, "return 0;"), code);

    [Theory]
    [InlineData("interface I{T Echo<T>(T value)where T:unmanaged;}", "static V Bad<C,V>(ref C item,V value)where C:I=>item.Echo(value);", "SHP3038")]
    [InlineData("interface I{T Echo<T>(T value);}", "static int Bad<C>(ref C item)where C:I=>item.Echo(input:7);", "SHP3049")]
    [InlineData("interface I{T Create<T>()where T:unmanaged;}", "static int Bad<C>(ref C item)where C:I=>item.Create();", "SHP3038")]
    [InlineData("interface I{T Echo<T>(T value);}interface J{T Echo<T>(T value);}", "static int Bad<C>(ref C item)where C:I,J=>item.Echo(7);", "SHP3042")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]ref T Get<T>(ref T value);}", "static ref int Bad<C>(ref C item)where C:I{int value=7;return ref item.Get(ref value);}", "SHP3010")]
    [InlineData("interface I{[return:BorrowedFrom(\"values\")]ref readonly T First<T>(ReadOnlySpan<T> values);}", "static int Bad<C>(ref C item)where C:I{int[] values={7};ref readonly int saved=ref item.First<int>(values);values=new[]{3};return saved;}", "OWN2002")]
    public void Generic_contract_calls_keep_constraints_and_borrow_sources(string types, string methods, string code) =>
        Reject(Source(types, methods, "return 0;"), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Direct_and_constrained_calls_reuse_one_implementation_instance()
    {
        var compilation = FrontendTests.Compile(Source(Identity, Forward, "Item item=new();return item.Echo(3)+Read(ref item,4);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var target = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "Item" &&
            function.Symbol.TypeArguments.SequenceEqual(new[] { TypeSymbol.Int }));
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, target.Symbol)));
        compilation.EmitLlvm();
    }

    [Fact]
    public void Unused_interface_generic_declarations_do_not_request_bodies()
    {
        var compilation = FrontendTests.Compile(Source("interface I{T Read<T>();}", "", "return 7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Container == "I");
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned" or "ref_return" or "overload_template" or "element_ref")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_generic_contracts_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
