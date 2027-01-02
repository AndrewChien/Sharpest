using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsumingCollectionTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        using Sharpest.Collections;
        struct Unit{}
        class Holder{public List<int> Items;public OwnedIterator<int> Source;}
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private const string Six = "int[] source={1,2,3,4,5,6};";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array", Six+"int[] value=[..source.IntoIter()];return value.Length*10+value[0]+value[5];", 67, 2, 0];
        yield return ["list", Six+"List<int> value=[..source.IntoIter()];return value.Count*100+value.Capacity*10+value[5];", 666, 2, 0];
        yield return ["construct", Six+"List<int> value=new(source.IntoIter());return value.Count*100+value.Capacity*10+value[5];", 666, 2, 0];
        yield return ["append_reserved", Six+"List<int> value=new(8){7,9};value.AddRange(source.IntoIter());return value.Count*100+value.Capacity*10+value[0]+value[7];", 893, 2, 0];
        yield return ["append_growth", Six+"List<int> value=new(2){7,9};value.AddRange(source.IntoIter());return value.Count*100+value.Capacity*10+value[0]+value[7];", 893, 2, 1];
        yield return ["insert_reserved", Six+"List<int> value=new(8){7,9};value.InsertRange(collection:source.IntoIter(),index:1);return value.Count*100+value.Capacity*10+value[0]+value[1]+value[6]+value[7];", 903, 2, 0];
        yield return ["insert_growth", Six+"List<int> value=new(2){7,9};value.InsertRange(1,source.IntoIter());return value.Count*100+value.Capacity*10+value[0]+value[1]+value[6]+value[7];", 903, 2, 1];
        yield return ["mixed_widen", Six+"long[] value=[9,..source.IntoIter(),7];return (int)(value.Length*10+value[0]+value[6]+value[7]);", 102, 2, 1];
        yield return ["empty", "int[] source={};int[] value=[..source.IntoIter()];return value.Length;", 0, 0, 0];
        yield return ["empty_reserved_source", "List<int> source=new(8);List<int> value=new();value.AddRange(source.IntoIter());return value.Count+value.Capacity;", 0, 1, 0];
        yield return ["source_field", "Holder value=new(){Items=new(4){7,9},Source=new int[]{1,2}.IntoIter()};value.Items.InsertRange(1,value.Source);return value.Items[1]+value.Items[2]+value.Items[3];", 12, 3, 0];
        yield return ["zero_size", "List<Unit> value=new(2){new(),new()};value.InsertRange(1,new Unit[]{new(),new(),new()}.IntoIter());return value.Count*10+value.Capacity;", 55, 0, 0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Iterator_sources_transfer_once_and_reserve_the_known_remaining_length(string name, string body,
        int expected, int allocations, int resizes)
    {
        _ = name;
        Check(Source(body), expected, allocations, resizes);
    }

    [Fact]
    public void All_collection_endpoints_transfer_owning_padded_values()
        => Check(OwnedSource(), 0, 11, 1, "6734812");

    [Fact]
    public void Iterator_sources_and_other_elements_execute_once_in_source_order()
        => Check(Source("int[] value=[Mark(9),..Input(),Mark(7)];List<int> list=new(8){5};list.InsertRange(collection:Input(),index:At());return value[1]+value[2]+list[1]+list[2];",
            "static int Mark(int value){Console.Write(value);return value;}static OwnedIterator<int> Input(){Console.Write(\"S\");return new int[]{1,2}.IntoIter();}static int At(){Console.Write(\"I\");return 1;}"), 6, 4, output:"9S7SI");

    [Fact]
    public void Spread_overload_selection_uses_the_real_consumed_element_type()
        => Check(Source("return Read([..new int[]{3,4}.IntoIter()]);",
            "static int Read(long[] value)=>(int)(value[0]+value[1]);static int Read(string[] value)=>99;"), 7, 2, 1);

    [Fact]
    public void Owning_spread_elements_can_be_consumed_by_user_conversions()
        => Check(Source("Leaf[] value=[..new Item[]{new(){Payload=new Leaf{Value=3}},new(){Payload=new Leaf{Value=4}}}.IntoIter()];return value[0].Value+value[1].Value;", types:"""
            class Leaf:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
            struct Item{public Leaf Payload;public static implicit operator Leaf(Item value)=>value.Payload;}
            """), 7, 4, 1, "34");

    [Fact]
    public void Explicit_generic_iterator_types_keep_intrinsic_consumption()
        => Check(Source(Six+"List<int> value=Build(source.IntoIter());Add(ref value,new int[]{7}.IntoIter());Insert(ref value,new int[]{8}.IntoIter());return value.Count*100+value[0]*10+value[7];",
            "static List<T> Build<T>(OwnedIterator<T> source)=>new(source);static void Add<T>(ref List<T> value,OwnedIterator<T> source){value.AddRange(source);}static void Insert<T>(ref List<T> value,OwnedIterator<T> source){value.InsertRange(0,source);}"), 887, 4, 1);

    [Fact]
    public void Generic_user_pattern_choices_are_not_replaced_by_concrete_iterator_consumption()
        => Check(Source("var source=new int[]{7}.IntoIter();int[] a=Spread(in source);List<int> b=Build(in source);List<int> value=new(8){9};Add(ref value,in source);Insert(ref value,in source);int sum=0;foreach(var item in source)sum+=item;return value.Count*100+a.Length*10+b.Count+sum;",
            "static int[] Spread<S>(in S source)=>[..source];static List<int> Build<S>(in S source)=>new(collection:source);static void Add<S>(ref List<int> value,in S source){value.AddRange(source);}static void Insert<S>(ref List<int> value,in S source){value.InsertRange(1,source);}", """
            static class Extensions{public static Cursor GetEnumerator<T>(this in T source)=>new Cursor();}
            struct Cursor{int i;public bool MoveNext(){i++;return i<=2;}public readonly int Current=>i;}
            """), 529, 4, 1);

    [Fact]
    public void Ref_iterator_inputs_can_be_consumed_then_restored_before_return()
        => Check(Source("var source=new int[]{1,2}.IntoIter();List<int> value=new();Fill(ref value,ref source);foreach(var item in source)value.Add(item);return value[0]+value[1]+value[2];",
            "static void Fill(ref List<int> value,ref OwnedIterator<int> source){value.AddRange(source);source=new int[]{7}.IntoIter();}"), 10, 3);

    [Theory]
    [InlineData("int[] source={1};int[] value=[..source.IntoIter()];return source.Length;", "", "OWN2001")]
    [InlineData("var source=new int[]{1}.IntoIter();List<int> value=new(source);value.AddRange(source);return 0;", "", "OWN2001")]
    [InlineData("var source=new int[]{1}.IntoIter();int[] value=[..source,..source];return 0;", "", "OWN2001")]
    [InlineData("List<int> value=new(){1};value.AddRange(value.IntoIter());return 0;", "", "OWN2002")]
    [InlineData("List<int> value=new(){1};value.InsertRange(0,value.IntoIter());return 0;", "", "OWN2002")]
    [InlineData("OwnedIterator<int> source;List<int> value=new(source);return 0;", "", "SHP2001")]
    [InlineData("List<long> value=new(new int[]{1}.IntoIter());return 0;", "", "SHP1004")]
    [InlineData("List<long> value=new();value.AddRange(new int[]{1}.IntoIter());return 0;", "", "SHP1004")]
    [InlineData("List<long> value=new();value.InsertRange(0,new int[]{1}.IntoIter());return 0;", "", "SHP1004")]
    [InlineData("Span<int> value=[..new int[]{1}.IntoIter()];return 0;", "", "SHP3056")]
    [InlineData("var source=new int[]{1}.IntoIter();return source.Length;", "", "SHP3003")]
    [InlineData("return 0;", "static void Bad(in OwnedIterator<int> source){List<int> value=new(source);}", "OWN2006")]
    [InlineData("return 0;", "static void Bad(ref List<int> value,ref OwnedIterator<int> source){value.AddRange(source);}", "OWN2001")]
    [InlineData("var source=new int[]{1}.IntoIter();List<int> value=new();value.InsertRange(collection:source,index:Drain(source));return 0;", "static int Drain(OwnedIterator<int> source){foreach(var item in source){}return 0;}", "OWN2002")]
    public void Moves_element_identity_and_existing_borrow_contracts_are_enforced(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_consuming_collections_preserve_fields_order_and_single_destruction(bool optimize)
    {
        var compilation = FrontendTests.Compile(OwnedSource());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "consuming-collections.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("6734812", result.StandardOutput);
    }

    private static string OwnedSource() => Source("""
        List<Item> value=new(new Item[]{Make(7),Make(8)}.IntoIter());
        value.AddRange(new Item[]{Make(1),Make(2)}.IntoIter());
        value.InsertRange(1,new Item[]{Make(3),Make(4)}.IntoIter());
        Item[] output=[..value.IntoIter()];
        for(int i=0;i<output.Length;i++){
            int expected=i==0?7:i==1?3:i==2?4:i==3?8:i==4?1:2;
            if(output[i].Tag!=(byte)expected||output[i].Mark!='中'||output[i].Payload.Value!=expected)return 1;
        }
        Console.Write(output.Length);return 0;
        """, "static Item Make(int value)=>new Item{Tag=(byte)value,Payload=new Leaf{Value=value},Mark='中'};", """
        struct Item{public byte Tag;public Leaf Payload;public char Mark;}
        class Leaf:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        """);

    private static void Check(string source, int expected, int allocations, int resizes = 0, string output = "")
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }
}
