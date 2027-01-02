using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PatternListAddRangeTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        struct Numbers{
            public int Count;public int Calls;
            public Cursor GetEnumerator(){Calls++;return new Cursor{Count=Count};}
        }
        struct Cursor{
            public int Count;int i;
            public bool MoveNext(){i++;return i<=Count;}
            public readonly int Current=>i;
        }
        class Holder{public List<int> Items;public Numbers Source;}
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["reserved", "Numbers source=new(){Count=3};List<int> value=new(8){7};value.AddRange(source);return value.Count*100+value.Capacity*10+value[3]+source.Calls;", 484, 1, 0];
        yield return ["named", "List<int> value=new();value.AddRange(collection:new Numbers{Count=3});return value.Count*10+value.Capacity;", 34, 1, 0];
        yield return ["empty", "List<int> value=new();value.AddRange(new Numbers());return value.Count+value.Capacity;", 0, 0, 0];
        yield return ["growth", "List<int> value=new(1){7};value.AddRange(new Numbers{Count=4});return value.Count*10+value.Capacity;", 58, 1, 3];
        yield return ["repeat", "Numbers source=new(){Count=2};List<int> value=new();value.AddRange(source);value.AddRange(source);return value.Count*10+source.Calls;", 42, 1, 0];
        yield return ["field", "Holder holder=new(){Items=new(),Source=new(){Count=3}};holder.Items.AddRange(holder.Source);return holder.Items[2]+holder.Source.Calls;", 4, 2, 0];
        yield return ["read_target_count", "List<int> value=new(){7,9};value.AddRange(new Numbers{Count=value.Count});return value.Count*10+value[3];", 42, 1, 0];
        yield return ["temporary_receiver", "new List<int>().AddRange(new Numbers{Count=3});return 7;", 7, 1, 0];
        yield return ["receiver_once", "int trace=0;List<int> value=new();Get(ref value,ref trace).AddRange(Make(ref trace));return trace*100+value[2];", 1203, 1, 0,
            "static ref List<int> Get(ref List<int> value,ref int trace){trace=trace*10+1;return ref value;}static Numbers Make(ref int trace){trace=trace*10+2;return new Numbers{Count=3};}"];
        yield return ["source_released", "Numbers source=new(){Count=3};List<int> value=new();value.AddRange(source);source.Count=9;value.Add(7);return value[2]+value[3]+source.Count;", 19, 1, 0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Appends_preserve_prefix_growth_once_evaluation_and_target_storage(string name, string body,
        int expected, int allocations, int resizes, string methods = "")
    {
        _ = name;
        Check(Source(body, methods), expected, allocations, resizes);
    }

    [Fact]
    public void Source_and_current_execute_once_and_cleanup_follows_enumeration()
    {
        var source = Source("List<int> value=new(){7};value.AddRange(Make());Console.Write(9);return value.Count*10+value[2];",
            "static Values Make(){Console.Write(\"S\");return new Values();}", """
            struct Values{public E GetEnumerator(){Console.Write("G");return new E();}}
            class E:IDisposable{int i;public bool MoveNext(){Console.Write("M");i++;return i<=2;}public int Current{get{Console.Write("C");return i;}}public void Dispose(){Console.Write("D");}}
            """);
        Check(source, 32, 2, output:"SGMCMCMD9");
    }

    [Fact]
    public void Independent_owning_current_is_transferred_without_a_staging_buffer()
        => Check(OwnedSource("List<Item> value=new(4){new Item{Value=7}};value.AddRange(new Values());return value.Count*10+value.Capacity;"),
            34, 5, output:"E712");

    [Fact]
    public void Temporary_owning_source_lives_through_its_borrowed_enumerator()
    {
        var source = Source("List<int> value=new();value.AddRange(new Owner{Data=new int[]{3,4}});Console.Write(9);return value[0]+value[1];", types:"""
            class Owner:IDisposable{public int[] Data;public E GetEnumerator()=>new E(Data);public void Dispose(){Console.Write("S");}}
            ref struct E{
                readonly ReadOnlySpan<int> data;int i;public E(ReadOnlySpan<int> input){data=input;i=0;}
                public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}
                public readonly ref readonly int Current=>ref data[i-1];
            }
            """);
        Check(source, 7, 3, output:"S9");
    }

    [Fact]
    public void Borrowed_enumerator_and_reference_current_copy_then_restore_permissions()
    {
        var source = BorrowedSource("int[] data={3,4};List<int> value=new();value.AddRange(new Values(data));data[0]=9;return value[0]+value[1];");
        Check(source, 7, 2);
    }

    [Theory]
    [InlineData("int[] source={9};", 2)]
    [InlineData("string source=\"ignored\";", 1)]
    [InlineData("int source=9;", 1)]
    public void Template_extension_choice_survives_intrinsic_concrete_sources(string input, int allocations)
    {
        var source = Source(input + "List<int> value=new();Append(ref value,source);return value.Count*10+value[2];",
            "static void Append<S>(ref List<int> value,S source){value.AddRange(source);}", """
            static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=3};}
            """);
        Check(source, 33, allocations);
    }

    [Fact]
    public void Constrained_sources_enumerators_and_owning_current_keep_the_contract()
    {
        var source = OwnedSource("List<Item> value=new();Values source=new();Append<Values,E,Item>(ref value,ref source);return value[0].Value+value[1].Value;")
            .Replace("struct Values{", "interface ISource<E>{E GetEnumerator();}interface ICursor<T>{bool MoveNext();T Current{get;}}struct Values:ISource<E>{")
            .Replace("class E:IDisposable{", "class E:IDisposable,ICursor<Item>{")
            .Replace("static class Program{", "static class Program{static void Append<S,E,T>(ref List<T> value,ref S source)where S:ISource<E>where E:ICursor<T>{value.AddRange(source);}");
        Check(source, 3, 4, output:"E12");
    }

    [Fact]
    public void In_extension_keeps_the_owning_source_available()
    {
        var source = Source("Owner source=new(){Data=new int[]{7}};List<int> value=new();value.AddRange(source);source.Data[0]=9;return value[0]+source.Data[0];", types:"""
            class Owner{public int[] Data;}
            static class Extensions{public static Cursor GetEnumerator(this in Owner source)=>new Cursor{Count=source.Data.Length};}
            """);
        Check(source, 10, 3);
    }

    [Fact]
    public void A_value_extension_consumes_its_owning_source_once()
    {
        var source = Source("Owner source=new(){Data=new int[]{7}};List<int> value=new();value.AddRange(source);return value[0];", types:"""
            struct Owner{public int[] Data;}
            static class Extensions{public static Cursor GetEnumerator(this Owner source)=>new Cursor{Count=source.Data[0]};}
            """);
        Check(source, 1, 2, resizes:1);
        Reject(source.Replace("return value[0];", "return source.Data[0];"), "OWN2001");
    }

    [Fact]
    public void Template_source_calls_have_a_separate_binding_from_the_enumerator()
    {
        var source = Source("Factory factory=new();List<int> value=new();Append<Factory,Numbers>(ref value,ref factory);return value[2]+factory.Calls;",
            "static void Append<F,S>(ref List<int> value,ref F factory)where F:IFactory<S>where S:ISource{value.AddRange(factory.Create());}", """
            interface IFactory<S>{S Create();}interface ISource{Cursor GetEnumerator();}
            struct Factory:IFactory<Numbers>{public int Calls;public Numbers Create(){Calls++;return new Numbers{Count=3};}}
            """).Replace("struct Numbers{", "struct Numbers:ISource{");
        Check(source, 4, 1);
    }

    [Fact]
    public void Params_extension_and_tuple_names_keep_element_identity()
    {
        var source = Source("List<(int Key,bool Active)> value=new();value.AddRange(new Pairs());return value[0].Active?value[0].Key:0;", types:"""
            struct Pairs{}
            static class Extensions{public static E GetEnumerator(this Pairs source,params int[] unused)=>new E();}
            struct E{int i;public bool MoveNext(){i++;return i<=1;}public readonly(int Old,bool On)Current=>(7,true);}
            """);
        Check(source, 7, 1);
    }

    [Fact]
    public void Conditional_reference_receiver_selects_one_target_before_source_evaluation()
    {
        var source = Source("List<int> first=new(){7};List<int> second=new(){9};bool choose=true;(choose?ref first:ref second).AddRange(new Numbers{Count=2});return first.Count*10+second.Count;");
        Check(source, 31, 2);
    }

    [Fact]
    public void Optional_extension_and_zero_sized_elements_reuse_existing_rules()
    {
        var source = Source("List<Unit> value=new();value.AddRange(new Units());return value.Count*10+value.Capacity;", types:"""
            struct Unit{}struct Units{}
            static class Extensions{public static E GetEnumerator(this Units source,int count=5)=>new E{Count=count};}
            struct E{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public readonly Unit Current=>new Unit();}
            """);
        Check(source, 58, 0);
    }

    [Theory]
    [InlineData("List<long> value=new();value.AddRange(new Numbers{Count=3});return 0;", "", "SHP1004")]
    [InlineData("List<int> value=new();value.AddRange(new Bad());return 0;", "struct Bad{}", "SHP3017")]
    [InlineData("List<int> value=new();Numbers source;value.AddRange(source);return 0;", "", "SHP2001")]
    [InlineData("List<int> value;value.AddRange(new Numbers());return 0;", "", "SHP2001")]
    [InlineData("List<int> value=new();value.AddRange(Mutate(ref value));return 0;", "", "OWN2002")]
    [InlineData("List<int> value=new(){7};ref int item=ref value[0];value.AddRange(new Numbers());return item;", "", "OWN2002")]
    [InlineData("List<int> value=new(){7};ReadOnlySpan<int> view=CollectionsMarshal.AsSpan(value);value.AddRange(new Numbers());return view[0];", "", "OWN2002")]
    public void Invalid_elements_states_and_conflicting_target_uses_are_rejected(string body, string types, string code)
        => Reject(Source(body, "static Numbers Mutate(ref List<int> value){value.Clear();return new Numbers();}", types), code);

    [Theory] [InlineData(0)] [InlineData(1)]
    public void An_enumerator_borrowing_the_target_cannot_cross_append_activation(int count)
        => Reject(BorrowedSource("List<int> value=new(){7};value.AddRange(new Values(CollectionsMarshal.AsSpan(value).Slice(0," + count + ")));return 0;"), "OWN2002");

    [Fact]
    public void Readonly_target_and_mutable_source_permissions_are_checked_before_lowering()
    {
        Reject(Source("return 0;", "static void Bad(in List<int> value){value.AddRange(new Numbers());}"), "SHP3006");
        Reject(Source("return 0;", "static void Bad(ref List<int> value,in Numbers source){value.AddRange(source);}"), "SHP3006");
    }

    [Fact]
    public void Borrowed_owning_current_cannot_be_moved_into_the_target()
    {
        var source = OwnedSource("List<Item> value=new();value.AddRange(new Values());return 0;")
            .Replace("public Item Current=>new Item{Value=i};", "Item item=new Item{Value=7};public ref readonly Item Current=>ref item;");
        Reject(source, "OWN2003");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_append_preserves_original_prefix_growth_and_owned_cleanup(bool optimize)
    {
        var source = OwnedSource("List<Item> value=new(1){new Item{Value=7}};value.AddRange(new Values());Console.Write(value.Count*10+value.Capacity);return 0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pattern-add-range.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("E34712", result.StandardOutput);
    }

    private static string OwnedSource(string body) => Source(body, types:"""
        struct Values{public E GetEnumerator()=>new E();}
        class E:IDisposable{int i;public bool MoveNext(){i++;return i<=2;}public Item Current=>new Item{Value=i};public void Dispose(){Console.Write("E");}}
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        """);

    private static string BorrowedSource(string body) => Source(body, types:"""
        readonly ref struct Values{
            readonly ReadOnlySpan<int> data;public Values(ReadOnlySpan<int> input){data=input;}
            public E GetEnumerator()=>new E(data);
        }
        ref struct E{
            readonly ReadOnlySpan<int> data;int i;public E(ReadOnlySpan<int> input){data=input;i=0;}
            public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}
            public readonly ref readonly int Current=>ref data[i-1];
        }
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
