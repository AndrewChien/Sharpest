using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DeconstructionOverloadTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private const string PairMethods = "public void Deconstruct(out int a,out int b){a=Value;b=4;Value++;}public void Deconstruct(out int a,out int b,out int c){a=Value;b=2;c=2;}";
    private const string Item = "struct Item{public int Value;"+PairMethods+"}";
    private static string Source(string types, string body, string helpers = "") =>
        "using System;class Leaf{public int Value;}static class Program{public static int Main(){"+body+"}"+helpers+"}"+types;
    private static object[] Case(string name, string types, string body, string helpers = "", int allocations = 0) =>
        [name, Source(types,body,helpers), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("declaration", Item, "Item item=new(){Value=3};var(a,b)=item;return item.Value==3?a+b:0;");
        yield return Case("three_outputs", Item, "var(a,b,c)=new Item{Value=3};return a+b+c;");
        yield return Case("typed", Item, "(int a,int b)=new Item{Value=3};return a+b;");
        yield return Case("assignment", Item, "int a=0,b=0;(a,b)=new Item{Value=3};return a+b;");
        yield return Case("mixed", Item, "int a=0;(a,int b)=new Item{Value=3};return a+b;");
        yield return Case("nested", Item+"struct Outer{public void Deconstruct(out Item item,out int tag){item=new(){Value=3};tag=7;}public void Deconstruct(out bool a,out bool b,out bool c){a=false;b=false;c=false;}}", "var((a,b),tag)=new Outer();return tag==7?a+b:0;");
        yield return Case("foreach", Item, "Item[] values=[new(){Value=3}];int sum=0;foreach(var(a,b)in values)sum+=a+b;return values[0].Value==3?sum:0;", allocations:1);
        yield return Case("foreach_three", Item, "Item[] values=[new(){Value=3}];int sum=0;foreach(var(a,b,c)in values)sum+=a+b+c;return sum;", allocations:1);
        yield return Case("positional", Item, "Item item=new(){Value=3};return item is (var a,var b)&&item.Value==4?a+b:0;");
        yield return Case("positional_three", Item, "return new Item{Value=3} is (var a,var b,var c)?a+b+c:0;");
        yield return Case("switch", Item, "Item item=new(){Value=3};return item switch{(var a,var b)=>a+b};");
        yield return Case("receiver_once", "class Item{public int Value;"+PairMethods+"}", "int calls=0;var(a,b)=Once(ref calls);return calls==1?a+b:0;", "static Item Once(ref int calls){calls++;return new(){Value=3};}", 1);
        yield return Case("extension", "struct Item{public int Value;}static class Ops{public static void Deconstruct(this Item item,out int a,out int b){a=item.Value;b=4;}public static void Deconstruct(this Item item,out int a,out int b,out int c){a=0;b=0;c=0;}}", "var(a,b)=new Item{Value=3};return a+b;");
        yield return Case("generic_extension", "struct Box<T>where T:unmanaged{public T Value;}static class Ops{public static void Deconstruct<T>(this Box<T> item,out T a,out int b)where T:unmanaged{a=item.Value;b=4;}public static void Deconstruct<T>(this Box<T> item,out T a,out int b,out int c)where T:unmanaged{a=item.Value;b=0;c=0;}}", "var(a,b)=new Box<int>{Value=3};return a+b;");
        yield return Case("cross_host", "struct Item{}static class First{public static void Deconstruct<T>(this T item,out bool a,out bool b,out bool c)where T:unmanaged{a=false;b=false;c=false;}}static class Second{public static void Deconstruct<U>(this U item,out int a,out int b)where U:unmanaged{a=3;b=4;}}", "return Read(new Item());", "static int Read<V>(V item)where V:unmanaged{var(a,b)=item;return a+b;}");
        yield return Case("receiver_specificity", "struct Box<T>{}static class Ops{public static void Deconstruct<T>(this T item,out int a,out int b){a=0;b=0;}public static void Deconstruct<U>(this Box<U> item,out int a,out int b){a=3;b=4;}}", "var(a,b)=new Box<int>();return a+b;");
        yield return Case("nongeneric_preference", "static class Ops{public static void Deconstruct<T>(this T item,out int a,out int b){a=0;b=0;}public static void Deconstruct(this int item,out int a,out int b){a=3;b=4;}}", "int item=0;var(a,b)=item;return a+b;");
        yield return Case("template_keeps_extension", "struct Item{public void Deconstruct(out int a,out int b){a=0;b=0;}}static class Ops{public static void Deconstruct<T>(this T item,out int a,out int b)where T:unmanaged{a=3;b=4;}public static void Deconstruct<T>(this T item,out int a,out int b,out int c)where T:unmanaged{a=0;b=0;c=0;}}", "return Read(new Item());", "static int Read<V>(V item)where V:unmanaged{var(a,b)=item;return a+b;}");
        yield return Case("uninferred_candidate", "struct Item{public void Deconstruct<T>(out T a,out int b)where T:unmanaged{a=default;b=0;}public void Deconstruct(out int a,out int b){a=3;b=4;}}", "var(a,b)=new Item();return a+b;");
        yield return Case("constraint_candidate", "struct Item{}static class Ops{public static void Deconstruct<T>(this T item,out int a,out int b)where T:class{a=0;b=0;}public static void Deconstruct(this Item item,out int a,out int b){a=3;b=4;}}", "var(a,b)=new Item();return a+b;");
        yield return Case("interface_reordered", "interface I{void Deconstruct(out int a,out int b);void Deconstruct(out int a,out int b,out int c);}struct Item:I{public void Deconstruct(out int x,out int y,out int z){x=0;y=0;z=0;}public void Deconstruct(out int x,out int y){x=3;y=4;}}", "return Read(new Item());", "static int Read<T>(T item)where T:I{var(a,b)=item;return a+b;}");
        yield return Case("interface_extra_overload", "interface I{void Deconstruct(out int a,out int b);}struct Item:I{public void Deconstruct(out bool x,out bool y){x=false;y=false;}public void Deconstruct(out int x,out int y){x=3;y=4;}}", "return Read(new Item());", "static int Read<T>(T item)where T:I{var(a,b)=item;return a+b;}");
        yield return Case("generic_interface", "interface I<V>{void Deconstruct(out V a,out int b);void Deconstruct(out V a,out int b,out int c);}struct Item<V>:I<V>where V:unmanaged{public V Value;public void Deconstruct(out V x,out int y,out int z){x=Value;y=0;z=0;}public void Deconstruct(out V x,out int y){x=Value;y=4;}}", "return Read<Item<int>,int>(new(){Value=3});", "static int Read<C,V>(C item)where C:I<V>where V:unmanaged{var(a,b)=item;return b+3;}");
        yield return Case("interface_named_pattern", "interface I{void Deconstruct(out int first,out int second);void Deconstruct(out int first,out int second,out int third);}struct Item:I{public void Deconstruct(out int x,out int y,out int z){x=0;y=0;z=0;}public void Deconstruct(out int x,out int y){x=3;y=4;}}", "return Read(new Item());", "static int Read<T>(T item)where T:unmanaged,I=>item is(first:var a,second:var b)?a+b:0;");
        yield return Case("interface_foreach", "interface I{void Deconstruct(out int a,out int b);void Deconstruct(out int a,out int b,out int c);}struct Item:I{public int Value;public void Deconstruct(out int x,out int y,out int z){x=0;y=0;z=0;}public void Deconstruct(out int x,out int y){x=Value;y=4;}}", "Item[] values=[new(){Value=3}];return Read(values);", "static int Read<T>(T[] items)where T:unmanaged,I{int sum=0;foreach(var(a,b)in items)sum+=a+b;return sum;}", 1);
        yield return Case("owned_outputs", "class Item{public void Deconstruct(out Leaf a,out Leaf b){a=new(){Value=3};b=new(){Value=4};}public void Deconstruct(out Leaf a,out Leaf b,out int c){a=new();b=new();c=0;}}", "Item item=new();var(a,b)=item;return a.Value+b.Value;", allocations:3);
        yield return Case("owned_receiver", "struct Item{public Leaf Child;public void Deconstruct(out Leaf a,out int b){a=Child;Child=new(){Value=0};b=4;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "Item item=new(){Child=new(){Value=3}};var(a,b)=item;return a.Value+b;", allocations:2);
        yield return Case("generic_owner", "struct Box<T>where T:unmanaged{public T Value;public void Deconstruct(out T a,out int b){a=Value;b=4;}public void Deconstruct(out T a,out int b,out int c){a=Value;b=0;c=0;}}", "return Read(new Box<int>{Value=3});", "static int Read<V>(Box<V> item)where V:unmanaged{var(a,b)=item;return b+3;}");
        yield return Case("value_in_receiver", "struct Item{}static class Ops{public static void Deconstruct(this Item item,out int a,out int b){a=3;b=4;}public static void Deconstruct(this in Item item,out int a,out int b){a=0;b=0;}}", "Item item=new();var(a,b)=item;return a+b;");
        yield return Case("owned_query_outputs", "class Item{public void Deconstruct(out Leaf a,out Leaf b){a=new(){Value=3};b=new(){Value=4};}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "Item item=new();return item is({Value:3},{Value:4})?7:0;", allocations:3);
        yield return Case("foreach_owned_outputs", "class Item{[Sharpest.CompilerServices.ReadOnlyReceiver]public void Deconstruct(out Leaf a,out Leaf b){a=new(){Value=3};b=new(){Value=4};}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "Item[] values=[new()];int result=0;foreach(var(a,b)in values)result+=a.Value+b.Value;return result;", allocations:4);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Implicit_overloads_match_csharp_and_resources(string name,string source,int allocations)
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
        Assert.DoesNotContain(compilation.Hir.Types,t=>t.IsInterface);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "interface_named_pattern" or "owned_outputs")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_implicit_overloads_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("struct Item{public void Deconstruct(out int a,out int b){a=0;b=0;}public void Deconstruct(out bool a,out bool b){a=false;b=false;}}", "(int a,int b)=new Item();return 0;", "", "SHP3063")]
    [InlineData("struct Item{public void Deconstruct(out int a,out int b){a=0;b=0;}public void Deconstruct(out bool a,out bool b){a=false;b=false;}}", "return new Item() is(3,4)?7:0;", "", "SHP3063")]
    [InlineData("struct Item{}static class Ops{public static void Deconstruct(this Item item,out int a,out int b){a=0;b=0;}public static void Deconstruct(this Item item,out bool a,out bool b){a=false;b=false;}}", "(int a,int b)=new Item();return 0;", "", "SHP3054")]
    [InlineData("struct Item{public void Deconstruct<T>(out T a,out int b)where T:unmanaged{a=default;b=0;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "(int a,int b)=new Item();return 0;", "", "SHP3038")]
    [InlineData("struct Item{}static class Ops{public static void Deconstruct<T,U>(this T item,out U a,out int b)where U:unmanaged{a=default;b=0;}public static void Deconstruct(this Item item,out int a,out int b,out int c){a=0;b=0;c=0;}}", "(int a,int b)=new Item();return 0;", "", "SHP3038")]
    [InlineData("struct Item{public bool Deconstruct(out int a,out int b){a=0;b=0;return true;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "var(a,b)=new Item();return 0;", "", "SHP3052")]
    [InlineData("struct Item{private void Deconstruct(out int a,out int b){a=0;b=0;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "var(a,b)=new Item();return 0;", "", "SHP1006")]
    [InlineData("class Item{public void Deconstruct(out int a,out int b){a=0;b=0;}[Sharpest.CompilerServices.ReadOnlyReceiver]public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "return 0;", "static int Bad(in Item item){var(a,b)=item;return 0;}", "SHP3006")]
    [InlineData("struct Item{public Leaf Child;public void Deconstruct(out Leaf a,out int b){a=Child;Child=new();b=0;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "Item item=new(){Child=new()};var(a,b)=item;return item.Child.Value;", "", "OWN2001")]
    [InlineData("interface I{void Deconstruct(out int a,out int b);void Deconstruct(out int a,out int b,out int c);}", "return 0;", "static T Bad<T>(T item)where T:I{var(a,b)=item;return item;}", "OWN2001")]
    [InlineData("struct Item{}static class Ops{public static void Deconstruct<T>(this T item,out bool a,out bool b){a=false;b=false;}public static void Deconstruct(this Item item,out int a,out int b){a=3;b=4;}}", "var(a,b)=new Item();return 0;", "", "SHP3054")]
    public void Invalid_shapes_ambiguity_and_effects_are_rejected(string types,string body,string helpers,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,body,helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct Item{public void Deconstruct(out int a,out int b){a=0;b=0;}public void Deconstruct(out bool a,out bool b){a=false;b=false;}}", "(int a,int b)=new Item();return 0;")]
    [InlineData("struct Item{public void Deconstruct<T>(out T a,out int b){a=default;b=0;}}", "(int a,int b)=new Item();return 0;")]
    [InlineData("struct Item{}static class Ops{public static void Deconstruct<T>(this T item,out bool a,out bool b){a=false;b=false;}public static void Deconstruct(this Item item,out int a,out int b){a=3;b=4;}}", "var(a,b)=new Item();return 0;")]
    public void Actual_csharp_also_ignores_explicit_output_targets(string types,string body)
    {
        Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(Source(types,body)));
    }

    [Fact]
    public void Implicit_and_explicit_extension_calls_share_only_the_selected_generic_instance()
    {
        var compilation=FrontendTests.Compile(Source(
            "struct Box<T>where T:unmanaged{public T Value;}static class Ops{public static void Deconstruct<T>(this Box<T> item,out T a,out int b)where T:unmanaged{a=item.Value;b=4;}public static void Deconstruct<T>(this Box<T> item,out T a,out int b,out int c)where T:unmanaged{a=item.Value;b=0;c=0;}}",
            "Box<int> item=new(){Value=3};var(a,b)=item;item.Deconstruct(out var c,out var d);return a+b==c+d?7:0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        var instance=Assert.Single(compilation.Lir!.Functions,f=>f.Symbol.TypeArguments.Count!=0);
        var entry=Assert.Single(compilation.Lir.Functions,f=>f.Symbol.SourceName=="Main");
        Assert.Equal(2,entry.Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>().Count(call=>ReferenceEquals(call.Function,instance.Symbol)));
        compilation.EmitLlvm();
    }
}
