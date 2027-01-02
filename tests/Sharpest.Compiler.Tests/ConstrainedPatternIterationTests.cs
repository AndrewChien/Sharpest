using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ConstrainedPatternIterationTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private const string Contracts = """
        interface ISource<E>{E GetEnumerator();}
        interface ICursor{bool MoveNext();int Current{get;}}
        struct Cursor:ICursor{
            int next;
            public bool MoveNext(){next++;return next<=3;}
            public readonly int Current=>next;
        }
        struct Values:ISource<Cursor>{
            public int Requests;
            public Cursor GetEnumerator(){Requests++;return new Cursor();}
        }
        """;
    private const string Sum = "static int Sum<S,E>(ref S source)where S:ISource<E>where E:ICursor{int sum=0;foreach(var item in source)sum+=item;return sum;}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;" + Contracts + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int expected = 6, int allocations = 0) =>
        [name, Source(types, methods, body), expected, allocations];

    private const string GenericItems = """
        interface IItemCursor<T>{bool MoveNext();T Current{get;}}
        struct ItemCursor<T>:IItemCursor<T>where T:unmanaged{
            public T Value;int i;public bool MoveNext(){i++;return i<=3;}public readonly T Current=>Value;
        }
        struct ItemValues<T>:ISource<ItemCursor<T>>where T:unmanaged{
            public T Value;public ItemCursor<T> GetEnumerator()=>new ItemCursor<T>{Value=Value};
        }
        """;

    public static IEnumerable<object[]> Values()
    {
        yield return Case("source_constraint", "", "static int Sum<S>(ref S source)where S:ISource<Cursor>{int sum=0;foreach(var item in source)sum+=item;return sum;}", "Values source=new();return Sum(ref source);");
        yield return Case("both_constraints", "", Sum, "Values source=new();return Sum<Values,Cursor>(ref source);");
        yield return Case("source_keeps_storage", "", Sum, "Values source=new();int sum=Sum<Values,Cursor>(ref source);return sum+source.Requests;", 7);
        yield return Case("enumerator_constraint", "struct Factory<E>where E:ICursor,new(){public E GetEnumerator()=>new E();}", "static int Sum<E>(Factory<E> source)where E:ICursor,new(){int sum=0;foreach(var item in source)sum+=item;return sum;}", "return Sum(new Factory<Cursor>());");
        yield return Case("auto_current", "struct AutoCursor:ICursor{public int Current{get;private set;}public bool MoveNext(){Current++;return Current<=3;}}struct AutoValues:ISource<AutoCursor>{public AutoCursor GetEnumerator()=>new AutoCursor();}", Sum, "AutoValues source=new();return Sum<AutoValues,AutoCursor>(ref source);");
        yield return Case("mutable_current", "struct ReadingCursor:ICursor{int next;int reads;public bool MoveNext(){next++;return next<=3;}public int Current{get{reads++;return next*10+reads;}}}struct ReadingValues:ISource<ReadingCursor>{public ReadingCursor GetEnumerator()=>new ReadingCursor();}", Sum, "ReadingValues source=new();return Sum<ReadingValues,ReadingCursor>(ref source);", 66);
        yield return Case("overloads", "interface IOverSource<E>{E GetEnumerator();E GetEnumerator(int unused);}interface IOverCursor{bool MoveNext();bool MoveNext(int unused);int Current{get;}}struct OverCursor:IOverCursor{int i;public bool MoveNext(){i++;return i<=3;}public bool MoveNext(int unused)=>false;public readonly int Current=>i;}struct OverValues:IOverSource<OverCursor>{public OverCursor GetEnumerator()=>new OverCursor();public OverCursor GetEnumerator(int unused)=>new OverCursor();}", "static int Sum<S,E>(ref S source)where S:IOverSource<E>where E:IOverCursor{int sum=0;foreach(var item in source)sum+=item;return sum;}", "OverValues source=new();return Sum<OverValues,OverCursor>(ref source);");
        yield return Case("diamond", "interface ILeft:ISource<Cursor>{}interface IRight:ISource<Cursor>{}interface IBoth:ILeft,IRight{}struct BothValues:IBoth{public Cursor GetEnumerator()=>new Cursor();}", "static int Sum<S>(ref S source)where S:IBoth{int sum=0;foreach(var item in source)sum+=item;return sum;}", "BothValues source=new();return Sum(ref source);");
        yield return Case("forwarded_generic", "", Sum + "static int Forward<S,E>(ref S source)where S:ISource<E>where E:ICursor=>Sum<S,E>(ref source);", "Values source=new();return Forward<Values,Cursor>(ref source);");
        yield return Case("generic_owner", "struct Algorithm<S,E>where S:ISource<E>where E:ICursor{public S Source;public int Sum(){int sum=0;foreach(var item in Source)sum+=item;return sum;}}", "", "Algorithm<Values,Cursor> value=new(){Source=new()};return value.Sum();");
        yield return Case("hidden_owner_parameter", "struct Algorithm<S,E>where S:ISource<E>where E:ICursor{public S Source;public int Sum<E>(E ignored){int sum=0;foreach(var item in Source)sum+=item;return sum;}}", "", "Algorithm<Values,Cursor> value=new(){Source=new()};return value.Sum(true);");
        yield return Case("generic_local", "", "static int Sum<S,E>(ref S source)where S:ISource<E>where E:ICursor{static int Local<E>(ref S input,E ignored){int sum=0;foreach(var item in input)sum+=item;return sum;}return Local(ref source,true);}", "Values source=new();return Sum<Values,Cursor>(ref source);");
        yield return Case("source_call_binding", "interface IFactory<S>{S Create();}struct Factory:IFactory<Values>{public int Calls;public Values Create(){Calls++;return new Values();}}", "static int Sum<F,S,E>(ref F factory)where F:IFactory<S>where S:ISource<E>where E:ICursor{int sum=0;foreach(var item in factory.Create())sum+=item;return sum;}", "Factory factory=new();int sum=Sum<Factory,Values,Cursor>(ref factory);return sum+factory.Calls;", 7);
        yield return Case("two_specializations", "struct DoubleCursor:ICursor{int i;public bool MoveNext(){i++;return i<=3;}public readonly int Current=>i*2;}struct DoubleValues:ISource<DoubleCursor>{public DoubleCursor GetEnumerator()=>new DoubleCursor();}", Sum, "Values first=new();DoubleValues second=new();return Sum<Values,Cursor>(ref first)+Sum<DoubleValues,DoubleCursor>(ref second);", 18);
        yield return Case("readonly_source", "interface IReadSource<E>{[ReadOnlyReceiver]E GetEnumerator();}readonly struct ReadValues:IReadSource<Cursor>{public Cursor GetEnumerator()=>new Cursor();}", "static int Sum<S,E>(in S source)where S:IReadSource<E>where E:ICursor{int sum=0;foreach(var item in source)sum+=item;return sum;}", "ReadValues source=new();return Sum<ReadValues,Cursor>(in source);");
        yield return Case("tuple_current", "interface IPairCursor{bool MoveNext();(int,int) Current{get;}}struct PairCursor:IPairCursor{int i;public bool MoveNext(){i++;return i<=3;}public readonly (int,int) Current=>(i,i*10);}struct PairValues:ISource<PairCursor>{public PairCursor GetEnumerator()=>new PairCursor();}", "static int Sum<S,E>(ref S source)where S:ISource<E>where E:IPairCursor{int sum=0;foreach(var(a,b) in source)sum+=a+b;return sum;}", "PairValues source=new();return Sum<PairValues,PairCursor>(ref source);", 66);
        yield return Case("generic_current", GenericItems, "static T First<S,E,T>(ref S source)where S:ISource<E>where E:IItemCursor<T>where T:unmanaged{foreach(var item in source)return item;return default;}", "ItemValues<int> source=new(){Value=7};return First<ItemValues<int>,ItemCursor<int>,int>(ref source);", 7);
        yield return Case("generic_auto_current", GenericItems.Replace("public T Value;int i;public bool MoveNext(){i++;return i<=3;}public readonly T Current=>Value;", "public T Current{get;set;}int i;public bool MoveNext(){i++;return i<=3;}").Replace("new ItemCursor<T>{Value=Value}", "new ItemCursor<T>{Current=Value}"), "static T First<S,E,T>(ref S source)where S:ISource<E>where E:IItemCursor<T>where T:unmanaged{foreach(var item in source)return item;return default;}", "ItemValues<int> source=new(){Value=7};return First<ItemValues<int>,ItemCursor<int>,int>(ref source);", 7);
        yield return Case("hidden_current_parameter", GenericItems + "struct Algorithm<S,E,T>where S:ISource<E>where E:IItemCursor<T>where T:unmanaged{public S Source;public int Count<T>(T ignored){int count=0;foreach(var item in Source)count++;return count;}}", "", "Algorithm<ItemValues<int>,ItemCursor<int>,int> value=new(){Source=new(){Value=7}};return value.Count(true);", 3);
        yield return Case("class_source", "class ClassValues:ISource<Cursor>{public int Calls;public Cursor GetEnumerator(){Calls++;return new Cursor();}}", Sum, "ClassValues source=new();int sum=Sum<ClassValues,Cursor>(ref source);return sum+source.Calls;", 7, 1);
        yield return Case("break_and_continue", "", "static int Sum<S,E>(ref S source)where S:ISource<E>where E:ICursor{int sum=0;foreach(var item in source){if(item==1)continue;sum+=item;if(item==2)break;}return sum;}", "Values source=new();return Sum<Values,Cursor>(ref source);", 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Contract_patterns_match_csharp_values_and_resources(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions, value => value.Symbol.Id < 0);
        Assert.DoesNotContain(compilation.Hir.Types, type => type.IsInterface);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private const string OwnedTypes = """
        using System;
        interface ISource<E>{E GetEnumerator();}
        interface ICursor{bool MoveNext();Item Current{get;}}
        struct Values:ISource<Cursor>{public Cursor GetEnumerator()=>new Cursor();}
        class Cursor:ICursor,IDisposable{int i;public bool MoveNext(){i++;return i<=3;}public Item Current=>new Item{Value=i};public void Dispose(){Console.Write("E");}}
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        static class Program{public static int Main(){Values source=new();return Read<Values,Cursor>(ref source);}
        static int Read<S,E>(ref S source)where S:ISource<E>where E:ICursor{
        """;

    [Theory]
    [InlineData("int sum=0;foreach(var item in source)sum+=item.Value;return sum;", 6, "123E", 4)]
    [InlineData("foreach(var item in source){break;}return 0;", 0, "1E", 2)]
    [InlineData("foreach(var item in source){if(item.Value<3)continue;}return 0;", 0, "123E", 4)]
    [InlineData("foreach(var item in source)return item.Value;return 0;", 1, "1E", 2)]
    public void Owning_generic_enumerator_and_elements_are_released(string body, int expected, string output, int allocations)
    {
        var compilation = FrontendTests.Compile(OwnedTypes + body + "}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("", "static void Bad<S>(ref S source){foreach(var item in source){}}", "SHP3017")]
    [InlineData("interface IEmpty{}", "static void Bad<S>(ref S source)where S:IEmpty{foreach(var item in source){}}", "SHP3017")]
    [InlineData("", "static void Bad<S,E>(ref S source)where S:ISource<E>{foreach(var item in source){}}", "SHP3017")]
    [InlineData("", "static void Bad<S,E>(in S source)where S:ISource<E>where E:ICursor{foreach(var item in source){}}", "SHP3006")]
    [InlineData("interface IOther<E>{E GetEnumerator();}", "static void Bad<S,E>(ref S source)where S:ISource<E>,IOther<E>where E:ICursor{foreach(var item in source){}}", "SHP3042")]
    [InlineData("interface IOther{bool MoveNext();}", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:ICursor,IOther{foreach(var item in source){}}", "SHP3042")]
    [InlineData("interface IOther{int Current{get;}}", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:ICursor,IOther{foreach(var item in source){}}", "SHP3042")]
    [InlineData("interface IBad{int MoveNext();int Current{get;}}", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:IBad{foreach(var item in source){}}", "SHP3017")]
    [InlineData("interface IBad{bool MoveNext();[BorrowedFrom(\"this\")]ReadOnlySpan<int> Current{get;}}", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:IBad{foreach(var item in source){}}", "SHP3017")]
    [InlineData("", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:ICursor{foreach(ref var item in source){}}", "SHP3017")]
    [InlineData("", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:ICursor{foreach(var item in source)item++;}", "SHP3006")]
    [InlineData("", "static void Bad<S,E>(ref S source)where S:ISource<E>where E:ICursor{foreach(var item in source){ref int alias=ref item;}}", "SHP3006")]
    public void Unused_templates_require_valid_unambiguous_contracts(string types, string method, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, method, "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, value => value.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Owning_current_cannot_be_consumed_twice_inside_a_generic_loop()
    {
        var compilation = FrontendTests.Compile(OwnedTypes + "foreach(var item in source){Item moved=item;Item again=item;}return 0;}}");
        Assert.Contains(compilation.Diagnostics, value => value.Code == "OWN2001");
    }

    [Fact]
    public void Generic_owning_current_can_return_to_the_caller_once()
    {
        var source = OwnedTypes.Replace("interface ICursor{bool MoveNext();Item Current{get;}}", "interface ICursor<T>{bool MoveNext();T Current{get;}}")
            .Replace("class Cursor:ICursor,IDisposable", "class Cursor:ICursor<Item>,IDisposable")
            .Replace("return Read<Values,Cursor>(ref source);", "Item result=Read<Values,Cursor,Item>(ref source);Console.Write(result.Value);return 0;")
            .Replace("static int Read<S,E>(ref S source)where S:ISource<E>where E:ICursor{", "static T Read<S,E,T>(ref S source)where S:ISource<E>where E:ICursor<T>where T:new(){") +
            "foreach(var item in source)return item;return new T();}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("E11", result.StandardOutput);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_contract_pattern_uses_real_state_and_cleanup(bool optimize)
    {
        var source = OwnedTypes.Replace("static class Program", "interface IPlainCursor{bool MoveNext();int Current{get;}}struct PlainCursor:IPlainCursor{int i;public bool MoveNext(){i++;return i<=3;}public readonly int Current=>i;}struct PlainSource:ISource<PlainCursor>{public PlainCursor GetEnumerator()=>new PlainCursor();}static class Program")
            .Replace("public static int Main()", "static int Sum<S,E>(ref S input)where S:ISource<E>where E:IPlainCursor{int sum=0;foreach(var item in input)sum+=item;return sum;}public static int Main()") +
            "int sum=0;foreach(var item in source){if(item.Value==2)continue;sum+=item.Value;}PlainSource plain=new();sum+=Sum<PlainSource,PlainCursor>(ref plain);Console.Write(sum);return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "constrained-pattern.exe"), optimize: optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("123E10", result.StandardOutput);
    }
}
