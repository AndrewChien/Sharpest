using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class PatternCollectionSpreadTests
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
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array", "Numbers source=new(){Count=3};int[] value=[..source];return value.Length*10+value[0]+value[2]+source.Calls;", 35];
        yield return ["list", "List<int> value=[0,..new Numbers{Count=3},9];return value.Count*100+value.Capacity*10+value[3];", 553];
        yield return ["empty_array", "int[] value=[..new Numbers()];return value.Length;", 0];
        yield return ["empty_list", "List<int> value=[..new Numbers()];return value.Count+value.Capacity;", 0];
        yield return ["repeated", "Numbers source=new(){Count=2};int[] value=[..source,..source];return value.Length*10+source.Calls;", 42];
        yield return ["mixed", "int[] source={7,8};int[] value=[0,..source,..new Numbers{Count=2},9];source[0]=99;return value.Length*10+value[1]+value[4];", 69];
        yield return ["temporary_contiguous", "int[] value=[..new int[]{7},..new Numbers{Count=2}];return value[0]+value[2];", 9];
        yield return ["temporary_view", "int[] value=[..new int[]{7}.AsSpan(),..new Numbers{Count=2}];return value[0]+value[2];", 9];
        yield return ["widen", "byte[] source={7,8};long[] value=[..source,..new Numbers{Count=2}];return (int)(value[0]+value[3]);", 9];
        yield return ["argument", "return Read([..new Numbers{Count=3}]);", 6, "static int Read(int[] value)=>value[0]+value[1]+value[2];"];
        yield return ["overload", "return Read([..new Numbers{Count=3}]);", 6, "static int Read(int[] value)=>value[0]+value[1]+value[2];static int Read(string[] value)=>99;"];
        yield return ["return", "int[] value=Build();return value.Length*10+value[2];", 33, "static int[] Build()=>[..new Numbers{Count=3}];"];
        yield return ["condition", "bool choose=false;int[] value=choose?[9]:[..new Numbers{Count=3}];return value.Length;", 3];
        yield return ["nested", "int[][] value=[[..new Numbers{Count=3}]];return value[0][2];", 3];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Patterns_build_independent_collections(string name, string body, int expected, string methods = "")
    {
        _ = name;
        Check(Source(body, methods), expected);
    }

    [Fact]
    public void Source_and_current_are_evaluated_once_in_order_and_enumerator_is_disposed()
    {
        const string source = """
            using System;
            struct Values{public E GetEnumerator(){Console.Write("G");return new E();}}
            class E:IDisposable{
                int i;public bool MoveNext(){Console.Write("M");i++;return i<=2;}
                public int Current{get{Console.Write("C");return i;}}
                public void Dispose(){Console.Write("D");}
            }
            static class Program{
                static Values Make(){Console.Write("S");return new Values();}
                static int Mark(int n){Console.Write(n);return n;}
                public static int Main(){int[] value=[Mark(0),..Make(),Mark(9)];return value.Length*10+value[2];}
            }
            """;
        Check(source, 42, "0SGMCMCMD9");
    }

    [Fact]
    public void Independent_owning_current_values_are_transferred_without_cloning()
    {
        var source = OwnedSource("Item[] value=[..new Values()];return value[0].Value+value[1].Value;");
        Check(source, 3, "E12", allocations:4);
    }

    [Fact]
    public void Implicit_current_conversion_has_a_separate_binding_from_the_source()
    {
        var source = Source("long[] value=[..new Values()];return (int)(value[0]+value[1]);", types:"""
            struct Values{public E GetEnumerator()=>new E();}
            struct E{int i;public bool MoveNext(){i++;return i<=2;}public readonly Number Current=>new Number{Value=i};}
            struct Number{public int Value;public static implicit operator long(Number value)=>value.Value*10;}
            """);
        Check(source, 30);
    }

    [Fact]
    public void Constrained_enumerator_and_auto_current_keep_the_template_contract()
    {
        var source = Source("Values source=new();int[] value=Build<Values,E>(ref source);return value[0]+value[1]+value[2];",
            "static int[] Build<S,E>(ref S source)where S:ISource<E>where E:ICursor=>[..source];", """
            interface ISource<E>{E GetEnumerator();}
            interface ICursor{bool MoveNext();int Current{get;}}
            struct Values:ISource<E>{public E GetEnumerator()=>new E();}
            struct E:ICursor{public int Current{get;private set;}public bool MoveNext(){Current++;return Current<=3;}}
            """);
        Check(source, 6);
    }

    [Theory]
    [InlineData("int[] source={9};")]
    [InlineData("string source=\"ignored\";")]
    [InlineData("int source=9;")]
    public void Generic_extension_choice_survives_a_contiguous_concrete_source(string input)
    {
        var source = Source(input + "int[] value=Build(source);return value.Length*10+value[2];",
            "static int[] Build<T>(T source)=>[..source];", """
            static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=3};}
            """);
        Check(source, 33);
    }

    [Fact]
    public void Argument_overloads_keep_generic_extension_selection_after_specialization()
    {
        var source = Source("int[] source={9};return ReadGeneric(source);",
            "static int ReadGeneric<T>(T source)=>Read([..source]);static int Read(int[] value)=>value.Length*10+value[2];static int Read(string[] value)=>99;", """
            static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=3};}
            """);
        Check(source, 33);
    }

    [Fact]
    public void In_extension_borrows_the_owner_and_leaves_it_available()
    {
        var source = Source("Owner source=new(){Data=new int[]{7}};int[] value=[..source];source.Data[0]=9;return value[0]+source.Data[0];", types:"""
            class Owner{public int[] Data;}
            static class Extensions{public static Cursor GetEnumerator(this in Owner source)=>new Cursor{Count=source.Data.Length};}
            """);
        Check(source, 10, allocations:3);
    }

    [Fact]
    public void Generic_current_and_result_element_remain_target_typed()
    {
        var source = Source("Repeat<int> source=new(){Value=7};int[] value=Build(source);return value[0]+value[1];",
            "static T[] Build<T>(Repeat<T> source)where T:unmanaged=>[..source];", """
            struct Repeat<T>where T:unmanaged{public T Value;public Repeater<T> GetEnumerator()=>new Repeater<T>{Value=Value};}
            struct Repeater<T>where T:unmanaged{public T Value;int i;public bool MoveNext(){i++;return i<=2;}public readonly T Current=>Value;}
            """);
        Check(source, 14);
    }

    [Fact]
    public void In_current_conversion_reads_the_borrowed_owner_without_consuming_it()
    {
        var source = OwnedSource("int[] value=[..new Values()];return value[0]+value[1];")
            .Replace("public int Value;public void Dispose()", "public int Value;public static implicit operator int(in Item value)=>value.Value;public void Dispose()")
            .Replace("public Item Current=>new Item{Value=i};", "Item item=new Item{Value=7};public ref readonly Item Current=>ref item;");
        Check(source, 14, "E7", allocations:3);
    }

    [Fact]
    public void A_collection_result_cannot_hide_a_local_borrow_return()
        => Reject(Source("return 0;", "static ReadOnlySpan<int> Bad(){int[] value=[..new Numbers{Count=3}];return value;}"), "SHP3010");

    [Fact]
    public void Borrowed_enumerator_and_readonly_reference_current_copy_the_values()
    {
        var source = Source("int[] data={3,4};int[] value=[..new Values(data)];data[0]=9;return value[0]+value[1];", types:"""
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
        Check(source, 7, allocations:2);
    }

    [Theory]
    [InlineData("Span<int> value=[..new Numbers{Count=3}];return 0;", "SHP3056")]
    [InlineData("ReadOnlySpan<int> value=[..new Numbers{Count=3}];return 0;", "SHP3056")]
    [InlineData("byte[] value=[..new Numbers{Count=3}];return 0;", "SHP1004")]
    [InlineData("int[] source={7};int[] value=[..source,..new Numbers{Count=1},(source[0]=9)];return 0;", "OWN2002")]
    [InlineData("List<int> source=new(){7};int[] value=[..new Numbers{Count=1},..source,Mutate(ref source)];return 0;", "OWN2002")]
    public void Invalid_targets_conversions_and_conflicting_contiguous_sources_are_rejected(string body, string code)
    {
        Reject(Source(body, "static int Mutate(ref List<int> value){value.Clear();return 0;}"), code);
    }

    [Fact]
    public void Borrowed_owning_current_cannot_be_moved_into_the_result()
    {
        var source = OwnedSource("Item[] value=[..new Values()];return 0;")
            .Replace("public Item Current=>new Item{Value=i};", "Item item=new Item{Value=7};public ref readonly Item Current=>ref item;");
        Reject(source, "OWN2003");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_pattern_spread_preserves_ownership_order_and_final_capacity(bool optimize)
    {
        var source = OwnedSource("Item[] value=[..new Values()];List<int> counts=[0,..new Numbers{Count=3},9];Console.Write(counts.Count*10+counts.Capacity);Console.Write(value[0].Value+value[1].Value);return 0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pattern-collection.exe"), optimize:optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("E55312", result.StandardOutput);
    }

    private static string OwnedSource(string body) => Types + """
        struct Values{public E GetEnumerator()=>new E();}
        class E:IDisposable{int i;public bool MoveNext(){i++;return i<=2;}public Item Current=>new Item{Value=i};public void Dispose(){Console.Write("E");}}
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        static class Program{public static int Main(){
        """ + body + "}}";

    private static void Check(string source, int expected, string output = "", int? allocations = null)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(result.AllocationCount, result.DropCount);
        if (allocations is { } count) Assert.Equal(count, result.AllocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }
}
