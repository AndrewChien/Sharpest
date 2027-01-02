using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PatternListInsertRangeTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        struct Numbers{public int Count;public int Calls;public Cursor GetEnumerator(){Calls++;return new Cursor{Count=Count};}}
        struct Cursor{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public readonly int Current=>i;}
        class Holder{public List<int> Items;public Numbers Source;}
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["middle", "Numbers source=new(){Count=2};List<int> value=new(8){7,9};value.InsertRange(1,source);return value[0]*1000+value[1]*100+value[2]*10+value[3]+source.Calls;", 7130, 1, 0];
        yield return ["head", "List<int> value=new(4){7,9};value.InsertRange(0,new Numbers{Count=2});return value[0]*1000+value[1]*100+value[2]*10+value[3];", 1279, 1, 0];
        yield return ["tail", "List<int> value=new(4){7,9};value.InsertRange(value.Count,new Numbers{Count=2});return value[0]*1000+value[1]*100+value[2]*10+value[3];", 7912, 1, 0];
        yield return ["empty_target", "List<int> value=new();value.InsertRange(default,new Numbers{Count=2});return value.Count*10+value.Capacity+value[1];", 26, 1, 0];
        yield return ["empty_source", "Numbers source=new();List<int> value=new(2){7,9};value.InsertRange(1,source);return value.Count*100+value.Capacity*10+value[0]+value[1]+source.Calls;", 237, 1, 0];
        yield return ["growth", "List<int> value=new(2){7,9};value.InsertRange(1,new Numbers{Count=3});return value.Count*100+value.Capacity*10+value[4];", 589, 1, 2];
        yield return ["sibling_field", "Holder value=new(){Items=new(4){7,9},Source=new(){Count=2}};value.Items.InsertRange(1,value.Source);return value.Items[3]+value.Items[1]+value.Source.Calls;", 11, 2, 0];
        yield return ["temporary_target", "new List<int>{7}.InsertRange(0,new Numbers{Count=2});return 7;", 7, 1, 0];
        yield return ["snapshot_index", "int index=1;List<int> value=new(){7,9};value.InsertRange(index,Input(ref index));return index*100+value[0]*10+value[1];", 71, 1, 0,
            "static Numbers Input(ref int index){index=0;return new Numbers{Count=2};}"];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Inserts_preserve_order_capacity_and_real_storage(string name, string body, int expected, int allocations, int resizes, string methods = "")
    {
        _ = name;
        Check(Source(body, methods), expected, allocations, resizes);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Arguments_follow_source_order_after_the_receiver_and_before_enumeration(bool sourceFirst)
    {
        var call = sourceFirst ? "collection:Input(ref trace),index:At(ref trace)" : "At(ref trace),Input(ref trace)";
        var source = Source("int trace=0;List<int> value=new(4){7,9};Get(ref value,ref trace).InsertRange(" + call + ");return trace*100+value[1]*10+value[3];",
            "static ref List<int> Get(ref List<int> value,ref int trace){trace=1;return ref value;}static int At(ref int trace){trace=trace*10+2;return 1;}static Numbers Input(ref int trace){trace=trace*10+3;return new Numbers{Count=2};}");
        Check(source, sourceFirst ? 13219 : 12319, 1);
    }

    [Fact]
    public void Source_evaluation_and_each_current_happen_once_with_normal_cleanup()
        => Check(Source("List<int> value=new(){7,9};value.InsertRange(collection:Make(),index:At());Console.Write(9);return value[1]+value[2]+value[3];",
            "static Values Make(){Console.Write(\"S\");return new Values();}static int At(){Console.Write(\"I\");return 1;}", """
            struct Values{public E GetEnumerator(){Console.Write("G");return new E();}}
            class E:IDisposable{int i;public bool MoveNext(){Console.Write("M");i++;return i<=2;}public int Current{get{Console.Write("C");return i;}}public void Dispose(){Console.Write("D");}}
            """), 12, 2, output:"SIGMCMCMD9");

    [Fact]
    public void Owning_padded_elements_are_rotated_without_cloning_or_extra_buffers()
        => Check(OwnedSource(), 0, 6, 1, "E447128");

    [Fact]
    public void A_temporary_owning_source_lives_through_its_borrowed_enumerator()
        => Check(Source("List<int> value=new(){7,9};value.InsertRange(1,new Owner{Data=new int[]{3,4}});Console.Write(8);return value[0]+value[1]+value[2]+value[3];", types:"""
            class Owner:IDisposable{public int[] Data;public E GetEnumerator()=>new E(Data);public void Dispose(){Console.Write("S");}}
            ref struct E{readonly ReadOnlySpan<int> data;int i;public E(ReadOnlySpan<int> input){data=input;i=0;}public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}public readonly ref readonly int Current=>ref data[i-1];}
            """), 23, 3, output:"S8");

    [Fact]
    public void Borrowed_reference_current_restores_source_permissions()
        => Check(BorrowedSource("int[] data={3,4};List<int> value=new(){7,9};value.InsertRange(1,new Values(data));data[0]=8;return value[1]+value[2]+value[3]+data[0];"), 24, 2);

    [Theory]
    [InlineData("int[] source={9};", 2)]
    [InlineData("string source=\"ignored\";", 1)]
    [InlineData("int source=9;", 1)]
    public void Generic_pattern_choice_survives_intrinsic_concrete_sources(string input, int allocations)
        => Check(Source(input + "List<int> value=new(){7,9};Insert(ref value,source);return value[0]*1000+value[1]*100+value[2]*10+value[3];",
            "static void Insert<S>(ref List<int> value,S source){value.InsertRange(1,source);}",
            "static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=2};}"), 7129, allocations);

    [Fact]
    public void Constrained_enumeration_transfers_owning_results()
    {
        var source = OwnedSource()
            .Replace("value.InsertRange(1,new Values());", "Values source=new();Insert<Values,E,Item>(ref value,ref source);")
            .Replace("struct Values{", "interface ISource<E>{E GetEnumerator();}interface ICursor<T>{bool MoveNext();T Current{get;}}struct Values:ISource<E>{")
            .Replace("class E:IDisposable{", "class E:IDisposable,ICursor<Item>{")
            .Replace("static class Program{", "static class Program{static void Insert<S,E,T>(ref List<T> value,ref S source)where S:ISource<E>where E:ICursor<T>{value.InsertRange(1,source);}");
        Check(source, 0, 6, 1, "E447128");
    }

    [Fact]
    public void Extensions_preserve_readonly_sources_and_tuple_element_identity()
        => Check(Source("Owner source=new(){Data=new int[]{7}};List<(int Key,bool Active)> value=new(){(9,false)};value.InsertRange(0,source);return value[0].Active?value[0].Key+value[1].Key+source.Data[0]:0;", types:"""
            class Owner{public int[] Data;}
            static class Extensions{public static E GetEnumerator(this in Owner source,int count=1)=>new E{Count=count};}
            struct E{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public readonly(int Old,bool On)Current=>(7,true);}
            """), 23, 3);

    [Fact]
    public void Conditional_ref_targets_and_zero_sized_elements_keep_logical_counts()
        => Check(Source("List<Unit> first=new(2){new(),new()};List<Unit> second=new();bool choose=true;(choose?ref first:ref second).InsertRange(1,new Units());return first.Count*100+first.Capacity*10+second.Count;", types:"""
            struct Unit{}struct Units{}
            static class Extensions{public static E GetEnumerator(this Units source,params int[] unused)=>new E();}
            struct E{int i;public bool MoveNext(){i++;return i<=3;}public readonly Unit Current=>new Unit();}
            """), 580, 0);

    [Theory] [InlineData(-1)] [InlineData(2)]
    public void Invalid_index_is_checked_even_for_empty_sources_before_get_enumerator(int index)
    {
        var compilation = FrontendTests.Compile(Source("List<int> value=new(){7};value.InsertRange(" + index + ",new Invalid());return 0;", types:"""
            struct Invalid{public Cursor GetEnumerator(){int zero=0;int fail=1/zero;return new Cursor{Count=fail};}}
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("InsertRange", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<long> value=new();value.InsertRange(0,new Numbers());return 0;", "", "SHP1004")]
    [InlineData("List<int> value=new();Numbers source;value.InsertRange(0,source);return 0;", "", "SHP2001")]
    [InlineData("List<int> value;value.InsertRange(0,new Numbers());return 0;", "", "SHP2001")]
    [InlineData("List<int> value=new();int index;value.InsertRange(index,new Numbers());return 0;", "", "SHP2001")]
    [InlineData("List<int> value=new();value.InsertRange(Change(ref value),new Numbers());return 0;", "static int Change(ref List<int> value){value.Clear();return 0;}", "OWN2002")]
    [InlineData("List<int> value=new();value.InsertRange(0,Change(ref value));return 0;", "static Numbers Change(ref List<int> value){value.Clear();return new Numbers();}", "OWN2002")]
    [InlineData("List<int> value=new(){7};ref int item=ref value[0];value.InsertRange(0,new Numbers());return item;", "", "OWN2002")]
    [InlineData("List<int> value=new();Numbers source=new();value.InsertRange(collection:source,index:Change(ref source));return 0;", "static int Change(ref Numbers source){source.Count=2;return 0;}", "OWN2002")]
    public void Invalid_states_and_argument_conflicts_are_rejected(string body, string methods, string code)
        => Reject(Source(body, methods), code);

    [Theory] [InlineData(0)] [InlineData(1)]
    public void A_source_borrowing_the_target_cannot_cross_activation_even_if_empty(int count)
        => Reject(BorrowedSource("List<int> value=new(8){7};value.InsertRange(0,new Values(CollectionsMarshal.AsSpan(value).Slice(0," + count + ")));return 0;"), "OWN2002");

    [Fact]
    public void Readonly_permissions_and_owning_reference_current_are_rejected()
    {
        Reject(Source("return 0;", "static void Bad(in List<int> value){value.InsertRange(0,new Numbers());}"), "SHP3006");
        Reject(Source("return 0;", "static void Bad(ref List<int> value,in Numbers source){value.InsertRange(0,source);}"), "SHP3006");
        Reject(OwnedSource().Replace("public Item Current=>", "Item item=new Item{Payload=new Leaf{Value=1}};public ref readonly Item Current=>ref item;public Item Unused=>"), "OWN2003");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_insertion_preserves_owned_padded_values_and_cleanup(bool optimize)
    {
        var compilation = FrontendTests.Compile(OwnedSource());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pattern-insert-range.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("E447128", result.StandardOutput);
    }

    private static string OwnedSource() => Source("""
        List<Item> value=new(2){new(){Tag=7,Payload=new Leaf{Value=7},Mark='x'},new(){Tag=8,Payload=new Leaf{Value=8},Mark='y'}};
        value.InsertRange(1,new Values());
        if(value[0].Tag!=7||value[0].Mark!='x'||value[3].Tag!=8||value[3].Mark!='y'||value[1].Tag!=1||value[1].Mark!='中'||value[2].Tag!=2||value[2].Mark!='中')return 1;
        Console.Write(value.Count*10+value.Capacity);return 0;
        """, types:"""
        struct Item{public byte Tag;public Leaf Payload;public char Mark;}
        class Leaf:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        struct Values{public E GetEnumerator()=>new E();}
        class E:IDisposable{int i;public bool MoveNext(){i++;return i<=2;}public Item Current=>new Item{Tag=(byte)i,Payload=new Leaf{Value=i},Mark='中'};public void Dispose(){Console.Write("E");}}
        """);

    private static string BorrowedSource(string body) => Source(body, types:"""
        readonly ref struct Values{readonly ReadOnlySpan<int> data;public Values(ReadOnlySpan<int> input){data=input;}public E GetEnumerator()=>new E(data);}
        ref struct E{readonly ReadOnlySpan<int> data;int i;public E(ReadOnlySpan<int> input){data=input;i=0;}public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}public readonly ref readonly int Current=>ref data[i-1];}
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

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }
}
