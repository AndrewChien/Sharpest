using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceBorrowTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            [System.AttributeUsage(System.AttributeTargets.Method | System.AttributeTargets.Property)]
            public sealed class ReadOnlyReceiverAttribute : System.Attribute {}
            [System.AttributeUsage(System.AttributeTargets.ReturnValue | System.AttributeTargets.Property)]
            public sealed class BorrowedFromAttribute(params string[] sources) : System.Attribute {}
        }
        """;
    private const string RefContract = "interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref int Get(ref int value);}";
    private const string RefProvider = "readonly struct Item:I{public ref int Get(ref int renamed)=>ref renamed;}";
    private const string RefRead = "static ref int Read<T>(in T item,ref int value) where T:I=>ref item.Get(ref value);";
    private const string ViewContract = "interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"source\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> source);}";
    private const string ViewProvider = "readonly struct Item:I{public ReadOnlySpan<int> Get(ReadOnlySpan<int> renamed)=>renamed;}";
    private const string ViewRead = "static ReadOnlySpan<int> Read<T>(in T item,ReadOnlySpan<int> source) where T:I=>item.Get(source);";
    private const string OwnedTypes = "class Leaf{public int Value;}interface I{[return:BorrowedFrom(\"this\")]ref Leaf Get();}class Item:I{public int Keep;public Leaf Value;public ref Leaf Get()=>ref Value;}";
    private const string OwnedRead = "static ref Leaf Read<T>(ref T item) where T:I=>ref item.Get();";
    private static string Source(string body,string types,string methods="") =>
        "using System;using Sharpest.CompilerServices;static class Program{public static int Main(){"+body+"}"+methods+"}"+types;

    public static IEnumerable<object[]> Values()
    {
        yield return ["ref-input","Item item=new();int value=1;Read(in item,ref value)=7;return value;",RefContract+RefProvider,RefRead,0];
        yield return ["ref-last-use","Item item=new();int value=7;ref int saved=ref Read(in item,ref value);int result=saved;value=1;return result;",RefContract+RefProvider,RefRead,0];
        yield return ["ref-readonly","Item item=new();int value=7;return Read(in item,in value);","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref readonly int Get(in int value);}readonly struct Item:I{public ref readonly int Get(in int other)=>ref other;}","static ref readonly int Read<T>(in T item,in int value) where T:I=>ref item.Get(in value);",0];
        yield return ["view-input","Item item=new();int[] values={2,7,11};return Read(in item,values)[1];",ViewContract+ViewProvider,ViewRead,1];
        yield return ["view-last-use","Item item=new();int[] values={7};var view=Read(in item,values);int result=view[0];values=new int[]{3};return result;",ViewContract+ViewProvider,ViewRead,2];
        yield return ["mutable-view","Item item=new();int[] values={1,2};Span<int> view=Read(in item,values);view[0]=7;return values[1];","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"source\")]Span<int> Get(Span<int> source);}readonly struct Item:I{public Span<int> Get(Span<int> other)=>other.Slice(1);}","static Span<int> Read<T>(in T item,Span<int> source) where T:I=>item.Get(source);",1];
        yield return ["receiver-class","Item item=new(){Value=7};return Read(ref item);","interface I{[return:BorrowedFrom(\"this\")]ref int Get();}class Item:I{public int Value;public ref int Get()=>ref Value;}","static ref int Read<T>(ref T item) where T:I=>ref item.Get();",1];
        yield return ["receiver-view","Item item=new(){Values=new int[]{7}};return Read(in item)[0];","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"this\")]ReadOnlySpan<int> Get();}class Item:I{public int[] Values;[ReadOnlyReceiver]public ReadOnlySpan<int> Get()=>Values;}","static ReadOnlySpan<int> Read<T>(in T item) where T:I=>item.Get();",2];
        yield return ["getter-view","Item item=new(){Values=new int[]{7}};return Read(in item)[0];","interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ReadOnlySpan<int> View{get;}}class Item:I{public int[] Values;[ReadOnlyReceiver]public ReadOnlySpan<int> View=>Values;}","static ReadOnlySpan<int> Read<T>(in T item) where T:I=>item.View;",2];
        yield return ["indexer-view","Item item=new(){Values=new int[]{1,7}};return Read(in item,1)[0];","interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ReadOnlySpan<int> this[int start]{get;}}class Item:I{public int[] Values;[ReadOnlyReceiver]public ReadOnlySpan<int> this[int offset]{get{ReadOnlySpan<int> view=Values;return view.Slice(offset);}}}","static ReadOnlySpan<int> Read<T>(in T item,int start) where T:I=>item[start];",2];
        yield return ["multiple-view","Item item=new();int[] a={7};int[] b={11};return Read(in item,a,b,true)[0];","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"a\",\"b\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool first);}readonly struct Item:I{public ReadOnlySpan<int> Get(ReadOnlySpan<int> x,ReadOnlySpan<int> y,bool first){if(first)return x;return y;}}","static ReadOnlySpan<int> Read<T>(in T item,ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool first) where T:I=>item.Get(a,b,first);",2];
        yield return ["generic-interface","Item<int> item=new();int[] values={7};return Read<Item<int>,int>(in item,values)[0];","interface I<V>{[ReadOnlyReceiver][return:BorrowedFrom(\"source\")]ReadOnlySpan<V> Get(ReadOnlySpan<V> source);}readonly struct Item<V>:I<V>{public ReadOnlySpan<V> Get(ReadOnlySpan<V> other)=>other;}","static ReadOnlySpan<V> Read<C,V>(in C item,ReadOnlySpan<V> source) where C:I<V> =>item.Get(source);",1];
        yield return ["inheritance","Item item=new();int[] values={7};return Read(in item,values)[0];",ViewContract+"interface J:I{}"+ViewProvider.Replace(":I",":J"),ViewRead.Replace("T:I","T:J"),1];
        yield return ["diamond","Item item=new();int[] values={7};return Read(in item,values)[0];",ViewContract+"interface Left:I{}interface Right:I{}interface J:Left,Right{}"+ViewProvider.Replace(":I",":J"),ViewRead.Replace("T:I","T:J"),1];
        yield return ["static-empty","Item item=new();return Read(in item).Length+7;","interface I{[ReadOnlyReceiver][return:BorrowedFrom]ReadOnlySpan<int> Get();}readonly struct Item:I{public ReadOnlySpan<int> Get()=>ReadOnlySpan<int>.Empty;}","static ReadOnlySpan<int> Read<T>(in T item) where T:I=>item.Get();",0];
        yield return ["static-refinement","Item item=new();int[] values={1};return Read(in item,values).Length+7;",ViewContract+"readonly struct Item:I{public ReadOnlySpan<int> Get(ReadOnlySpan<int> source)=>ReadOnlySpan<int>.Empty;}",ViewRead,1];
        yield return ["borrowed-aggregate","Item item=new();int[] values={7};var part=Read(in item,values);return part.Values[0];","readonly ref struct Part{public readonly ReadOnlySpan<int> Values;public Part(ReadOnlySpan<int> value){Values=value;}}interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"source\")]Part Get(ReadOnlySpan<int> source);}readonly struct Item:I{public Part Get(ReadOnlySpan<int> other)=>new(other);}","static Part Read<T>(in T item,ReadOnlySpan<int> source) where T:I=>item.Get(source);",1];
        yield return ["generic-owner","Wrapper<Item> value=new(){Item=new()};int[] values={7};return value.Read(values)[0];",ViewContract+ViewProvider+"struct Wrapper<T> where T:I{public T Item;public ReadOnlySpan<int> Read(ReadOnlySpan<int> source)=>Item.Get(source);}","",1];
        yield return ["suffix-name","Item item=new();int[] values={7};return Read(in item,values)[0];",ViewContract.Replace("BorrowedFrom(","global::Sharpest.CompilerServices.BorrowedFromAttribute(")+ViewProvider,ViewRead,1];
        yield return ["ref-owned-projection","Item item=new(){Keep=11,Value=new(){Value=7}};return Read(ref item).Value;",OwnedTypes,OwnedRead,2];
        yield return ["ref-owned-replace","Item item=new(){Keep=11,Value=new(){Value=3}};Leaf old=Replace(ref Read(ref item));return old.Value+item.Value.Value-3;",OwnedTypes,OwnedRead+"static Leaf Replace(ref Leaf value){Leaf old=value;value=new(){Value=7};return old;}",3];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp_and_hir(string name,string body,string types,string methods,int allocations)
    {
        _=name;var source=Source(body,types,methods);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+Attributes));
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
    [InlineData("interface I{[BorrowedFrom(\"this\")]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"missing\")]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]ref int Get(int value);}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]ref int Get(out int value);}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\",\"this\")]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\")][return:BorrowedFrom]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(1)]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(source:\"this\")]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(Sources=\"this\")]ReadOnlySpan<int> Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\")]int Get();}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"this\")]ReadOnlySpan<int> View{get;}}","SHP3043")]
    [InlineData("interface I{[BorrowedFrom(\"index\")]ReadOnlySpan<int> this[int index]{get;}}","SHP3043")]
    [InlineData("interface I{[return:BorrowedFrom(\"value\")]ReadOnlySpan<int> Get(out ReadOnlySpan<int> value);}","SHP3043")]
    [InlineData("interface I{[return:Other.BorrowedFrom(\"this\")]ReadOnlySpan<int> Get();}","SHP0002")]
    [InlineData("interface I{ReadOnlySpan<int> View{[return:BorrowedFrom(\"this\")]get;}}","SHP0002")]
    [InlineData("class Item{[return:BorrowedFrom(\"value\")]public ref int Get(ref int value)=>ref value;}","SHP0002")]
    [InlineData("interface I{[return:BorrowedFrom]ReadOnlySpan<int> Get();}class Item:I{public int[] Values;public ReadOnlySpan<int> Get()=>Values;}","SHP3044")]
    [InlineData("interface I{[BorrowedFrom]ReadOnlySpan<int> View{get;}}readonly ref struct Item:I{public ReadOnlySpan<int> View{get;}public Item(ReadOnlySpan<int> input){View=input;}}","SHP3044")]
    [InlineData("interface I{[return:BorrowedFrom(\"a\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> a,ReadOnlySpan<int> b);}readonly struct Item:I{public ReadOnlySpan<int> Get(ReadOnlySpan<int> x,ReadOnlySpan<int> y)=>y;}","SHP3044")]
    [InlineData("interface I{[return:BorrowedFrom(\"a\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> a,ReadOnlySpan<int> b);}readonly struct Item<U>:I{public ReadOnlySpan<int> Get(ReadOnlySpan<int> x,ReadOnlySpan<int> y)=>y;}","SHP3044")]
    [InlineData("interface I{[return:BorrowedFrom(\"a\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> a,ReadOnlySpan<int> b);}interface J{[return:BorrowedFrom(\"b\")]ReadOnlySpan<int> Get(ReadOnlySpan<int> a,ReadOnlySpan<int> b);}readonly struct Item:I,J{public ReadOnlySpan<int> Get(ReadOnlySpan<int> x,ReadOnlySpan<int> y)=>x;}","SHP3044")]
    public void Invalid_contracts_and_unused_implementations_are_rejected(string types,string code)
    {
        var c=FrontendTests.Compile(Source("return 0;",types));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("return 0;",RefContract+RefProvider,"static ref int Bad<T>(in T item) where T:I{int value=7;return ref item.Get(ref value);}","SHP3010")]
    [InlineData("return 0;",ViewContract+ViewProvider,"static ReadOnlySpan<int> Bad<T>(in T item) where T:I{int[] values={7};return item.Get(values);}","SHP3010")]
    [InlineData("return 0;",RefContract+RefProvider,"static int Bad<T>(in T item,ref int value) where T:I{ref int saved=ref item.Get(ref value);value=1;return saved;}","OWN2002")]
    [InlineData("return 0;",ViewContract+ViewProvider,"static int Bad<T>(in T item,ReadOnlySpan<int> values) where T:I=>item.Get(new int[]{7})[0];","SHP3010")]
    [InlineData("return 0;","interface I{[return:BorrowedFrom(\"this\")]ref int Get();}","static int Bad<T>(ref T item) where T:I{ref int value=ref item.Get();T old=item;return value;}","OWN2002")]
    [InlineData("return 0;","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"a\",\"b\")]Span<int> Get(Span<int> a,Span<int> b);}readonly struct Item:I{public Span<int> Get(Span<int> x,Span<int> y)=>x;}","static int Bad<T>(in T item,Span<int> a,Span<int> b) where T:I{var result=item.Get(a,b);b[0]=1;return result[0];}","OWN2002")]
    [InlineData("return 0;","interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref readonly int Get(in int value);}","static void Bad<T>(in T item,in int value) where T:I{item.Get(in value)=1;}","SHP3006")]
    [InlineData("return 0;",OwnedTypes,"static Leaf Bad<T>(ref T item) where T:I=>item.Get();","SHP3014")]
    [InlineData("return 0;",OwnedTypes,"static int Bad<T>(ref T item) where T:I{ref Leaf value=ref item.Get();T replacement=item;return value.Value;}","OWN2002")]
    [InlineData("Item item=new(){Keep=11,Value=new(){Value=7}};ref int value=ref Read(ref item);item.Keep=2;return value;",OwnedTypes,"static ref int Read<T>(ref T item) where T:I=>ref item.Get().Value;","OWN2002")]
    [InlineData("Item item=new(){Keep=11,Value=new(){Value=7}};ref int value=ref Read(ref item);item.Value=new(){Value=2};return value;",OwnedTypes,"static ref int Read<T>(ref T item) where T:I=>ref item.Get().Value;","OWN2002")]
    public void Unsafe_unused_templates_are_rejected(string body,string types,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,types,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach(var name in new[]{"receiver-class","receiver-view","getter-view","indexer-view","mutable-view","borrowed-aggregate"})
        {
            var row=Values().Single(v=>(string)v[0]==name);
            var events=name=="receiver-class"?new[]{"a1:4","d1"}:name=="mutable-view"?new[]{"a1:8","d1"}:name=="borrowed-aggregate"?new[]{"a1:4","d1"}:new[]{"a1:16",name=="indexer-view"?"a2:8":"a2:4","d2","d1"};
            yield return (Source((string)row[1],(string)row[2],(string)row[3]),events);
        }
        foreach(var name in new[]{"ref-owned-projection","ref-owned-replace"})
        {
            var row=Values().Single(v=>(string)v[0]==name);
            yield return (Source((string)row[1],(string)row[2],(string)row[3]),name=="ref-owned-projection"
                ? ["a1:16","a2:4","d2","d1"] : ["a1:16","a2:4","a3:4","d2","d3","d1"]);
        }
    }

    [Fact]
    public void Whole_source_contracts_keep_the_actual_pointer_separate_from_the_permission_anchor()
    {
        var c=FrontendTests.Compile(Source("Item item=new(){Keep=11,Value=new(){Value=7}};return Read(ref item).Value;",OwnedTypes,OwnedRead));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var read=Assert.Single(c.Hir!.Functions,f=>f.Symbol.FullName=="Program.Read<Item>");
        Assert.Contains(read.Symbol.BorrowReturnSources,s=>s.IsWholeSource && s.ParameterIndex==0 && s.Fields.Count==0);
        var get=Assert.Single(c.Hir.Functions,f=>f.Symbol.FullName=="Item.Get");
        Assert.False(Assert.Single(get.Symbol.BorrowReturnSources).IsWholeSource);
        Assert.Contains(c.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirLoad>(),
            load=>load.Source.Root.Type.Name=="Item" && load.Source.HasElementSource &&
                load.Source.Canonical.Fields.Count==0 && load.Source.Type==TypeSymbol.Int);
    }
}
