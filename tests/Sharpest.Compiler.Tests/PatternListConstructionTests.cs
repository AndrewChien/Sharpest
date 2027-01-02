using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PatternListConstructionTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        struct Numbers{
            public int Count;public int Calls;
            public Cursor GetEnumerator(){Calls++;return new Cursor{Count=Count};}
        }
        struct Cursor{
            public int Count;int i;
            public bool MoveNext(){i++;return i<=Count;}
            public readonly int Current=>i;
        }
        class Holder{public List<int> Items;}
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["unnamed", "Numbers source=new(){Count=3};List<int> value=new(source);return value.Count*100+value.Capacity*10+value[2]+source.Calls;", 344, 1, 0];
        yield return ["named", "List<int> value=new(collection:new Numbers{Count=3});return value.Count*10+value.Capacity;", 34, 1, 0];
        yield return ["explicit", "var value=new List<int>(new Numbers{Count=3});return value[0]+value[2];", 4, 1, 0];
        yield return ["empty", "List<int> value=new(new Numbers());return value.Count+value.Capacity;", 0, 0, 0];
        yield return ["growth", "List<int> value=new(new Numbers{Count=5});return value.Count*10+value.Capacity;", 58, 1, 1];
        yield return ["append", "List<int> value=new(new Numbers{Count=3}){9};return value.Count*100+value.Capacity*10+value[3];", 449, 1, 0];
        yield return ["append_growth", "List<int> value=new(new Numbers{Count=4}){9};return value.Count*100+value.Capacity*10+value[4];", 589, 1, 1];
        yield return ["members", "List<int> value=new(new Numbers{Count=3}){[0]=7,Capacity=6,[1]=9};return value.Count*100+value.Capacity*10+value[0]+value[1];", 376, 1, 1];
        yield return ["nested", "Holder[] value={new(){Items=new(new Numbers{Count=3})}};return value[0].Items[2];", 3, 3, 0];
        yield return ["return", "var value=Build();return value.Count*10+value.Capacity;", 34, 1, 0, "static List<int> Build()=>new(new Numbers{Count=3});"];
        yield return ["argument", "return Read(new(new Numbers{Count=3}));", 6, 1, 0, "static int Read(List<int> value)=>value[0]+value[1]+value[2];"];
        yield return ["repeat", "Numbers source=new(){Count=2};List<int> first=new(source);List<int> second=new(source);return first[1]+second[1]+source.Calls;", 6, 2, 0];
        yield return ["post_mutation", "Numbers source=new(){Count=3};List<int> value=new(source){Reset(ref source)};return source.Count+value[2]+value[3];", 10, 1, 0, "static int Reset(ref Numbers source){source.Count=0;return 7;}"];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Constructors_enumerate_once_keep_growth_and_then_apply_initializers(string name, string body,
        int expected, int allocations, int resizes, string methods = "")
    {
        _ = name;
        Check(Source(body, methods), expected, allocations, resizes);
    }

    [Fact]
    public void Source_current_disposal_and_initializers_execute_in_order()
    {
        var source = Source("List<int> value=new(Make()){Mark()};return value.Count*10+value.Capacity;", """
            static Values Make(){Console.Write("S");return new Values();}
            static int Mark(){Console.Write("I");return 9;}
            """, """
            struct Values{public E GetEnumerator(){Console.Write("G");return new E();}}
            class E:IDisposable{
                int i;public bool MoveNext(){Console.Write("M");i++;return i<=2;}
                public int Current{get{Console.Write("C");return i;}}
                public void Dispose(){Console.Write("D");}
            }
            """);
        Check(source, 34, 2, output:"SGMCMCMDI");
    }

    [Fact]
    public void Independent_owning_current_is_transferred_and_dropped_once()
        => Check(OwnedSource("List<Item> value=new(new Values()){new Item{Value=9}};return value.Count*10+value.Capacity;"),
            34, 5, output:"E129");

    [Fact]
    public void Constrained_enumerator_and_auto_current_use_the_original_contract()
    {
        var source = Source("Values source=new();var value=Build<Values,E>(ref source);return value[0]+value[1]+value[2];",
            "static List<int> Build<S,E>(ref S source)where S:ISource<E>where E:ICursor=>new(source);", """
            interface ISource<E>{E GetEnumerator();}
            interface ICursor{bool MoveNext();int Current{get;}}
            struct Values:ISource<E>{public E GetEnumerator()=>new E();}
            struct E:ICursor{public int Current{get;private set;}public bool MoveNext(){Current++;return Current<=3;}}
            """);
        Check(source, 6, 1);
    }

    [Theory]
    [InlineData("int[] source={9};", 2)]
    [InlineData("string source=\"ignored\";", 1)]
    [InlineData("int source=9;", 1)]
    public void Template_extension_choice_survives_intrinsic_concrete_sources(string input, int allocations)
    {
        var source = Source(input + "var value=Build(source);return value.Count*10+value[2];",
            "static List<int> Build<T>(T source)=>new(source);", """
            static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=3};}
            """);
        Check(source, 33, allocations);
    }

    [Theory]
    [InlineData("new(source)", 0, 7)]
    [InlineData("new(capacity:source)", 0, 7)]
    [InlineData("new(collection:source)", 3, 4)]
    public void Capacity_conversion_keeps_its_priority_and_named_collection_selects_the_pattern(string creation, int count, int capacity)
    {
        var source = Source("Dual source=new();List<int> value=" + creation + ";return value.Count*10+value.Capacity;", types:"""
            struct Dual{public static implicit operator int(Dual source)=>7;public Cursor GetEnumerator()=>new Cursor{Count=3};}
            """);
        Check(source, count*10+capacity, 1);
    }

    [Fact]
    public void In_extension_does_not_consume_the_source()
    {
        var source = Source("Owner source=new(){Data=new int[]{7}};List<int> value=new(source);source.Data[0]=9;return value[0]+source.Data[0];", types:"""
            class Owner{public int[] Data;}
            static class Extensions{public static Cursor GetEnumerator(this in Owner source)=>new Cursor{Count=source.Data.Length};}
            """);
        Check(source, 10, 3);
    }

    [Fact]
    public void Borrowed_enumerator_copies_reference_current_without_retaining_a_loan()
    {
        var source = Source("int[] data={3,4};List<int> value=new(new Values(data)){(data[0]=9)};return value[0]+value[1];", types:"""
            readonly ref struct Values{
                readonly ReadOnlySpan<int> data;public Values(ReadOnlySpan<int> input){data=input;}
                public E GetEnumerator()=>new E(data);
            }
            ref struct E{
                readonly ReadOnlySpan<int> data;int i;
                public E(ReadOnlySpan<int> input){data=input;i=0;}
                public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}
                public readonly ref readonly int Current=>ref data[i-1];
            }
            """);
        Check(source, 7, 2);
    }

    [Fact]
    public void Generic_current_and_tuple_names_keep_element_identity()
    {
        var source = Source("Repeat<int> source=new(){Value=7};var first=Build(source);List<(int Key,bool Active)> second=new(new Pairs());return first[0]+(second[0].Active?second[0].Key:0);",
            "static List<T> Build<T>(Repeat<T> source)where T:unmanaged=>new(source);", """
            struct Repeat<T>where T:unmanaged{public T Value;public E<T> GetEnumerator()=>new E<T>{Value=Value};}
            struct E<T>where T:unmanaged{public T Value;int i;public bool MoveNext(){i++;return i<=2;}public readonly T Current=>Value;}
            struct Pairs{public PairCursor GetEnumerator()=>new PairCursor();}
            struct PairCursor{int i;public bool MoveNext(){i++;return i<=1;}public readonly(int Old,bool On)Current=>(7,true);}
            """);
        Check(source, 14, 2);
    }

    [Fact]
    public void Constrained_owning_current_does_not_require_a_copy_proof()
    {
        var source = OwnedSource("Values source=new();var value=Build<Values,E,Item>(ref source);return value[0].Value+value[1].Value;")
            .Replace("struct Values{", "interface ISource<E>{E GetEnumerator();}interface ICursor<T>{bool MoveNext();T Current{get;}}struct Values:ISource<E>{")
            .Replace("class E:IDisposable{", "class E:IDisposable,ICursor<Item>{")
            .Replace("static class Program{", "static class Program{static List<T> Build<S,E,T>(ref S source)where S:ISource<E>where E:ICursor<T> => new(source);");
        Check(source, 3, 4, output:"E12");
    }

    [Fact]
    public void Zero_sized_elements_keep_logical_growth_without_allocating()
    {
        var source = Source("List<Unit> value=new(new Units());return value.Count*10+value.Capacity;", types:"""
            struct Unit{}
            struct Units{public E GetEnumerator()=>new E();}
            struct E{int i;public bool MoveNext(){i++;return i<=5;}public readonly Unit Current=>new Unit();}
            """);
        Check(source, 58, 0);
    }

    [Theory]
    [InlineData("List<long> value=new(new Numbers{Count=3});return 0;", "", "SHP1004")]
    [InlineData("List<int> value=new(new Bad());return 0;", "struct Bad{}", "SHP3017")]
    [InlineData("List<int> value=new(collection:3);return 0;", "", "SHP3017")]
    [InlineData("List<int> value=new(collection:\"text\");return 0;", "", "SHP3024")]
    [InlineData("Numbers source;List<int> value=new(source);return 0;", "", "SHP2001")]
    [InlineData("List<int> value=new(new Bad());return 0;", "struct Bad{public E GetEnumerator()=>new E();}struct E{public int MoveNext()=>1;public int Current=>1;}", "SHP3017")]
    public void Invalid_protocols_elements_and_sources_are_rejected(string body, string types, string code)
        => Reject(Source(body, types:types), code);

    [Fact]
    public void Borrowed_owning_current_cannot_be_consumed_by_the_constructor()
    {
        var source = OwnedSource("List<Item> value=new(new Values());return 0;")
            .Replace("public Item Current=>new Item{Value=i};", "Item item=new Item{Value=7};public ref readonly Item Current=>ref item;");
        Reject(source, "OWN2003");
    }

    [Fact]
    public void Borrowed_collection_result_cannot_escape_a_local_owner()
        => Reject(Source("return 0;", "static ReadOnlySpan<int> Bad(){List<int> value=new(new Numbers{Count=3});return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(value);}"), "SHP3010");

    [WindowsTheory] [InlineData(true)]
    public async Task Native_constructor_preserves_growth_owned_elements_and_disposal(bool optimize)
    {
        var source = OwnedSource("List<Item> value=new(new Values()){new Item{Value=9}};Console.Write(value.Count*10+value.Capacity);return 0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pattern-list.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("E34129", result.StandardOutput);
    }

    private static string OwnedSource(string body) => Source(body, types:"""
        struct Values{public E GetEnumerator()=>new E();}
        class E:IDisposable{int i;public bool MoveNext(){i++;return i<=2;}public Item Current=>new Item{Value=i};public void Dispose(){Console.Write("E");}}
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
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
