using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class PatternIterationTests
{
    private const string RangeTypes = """
        struct Range {
            public int Start; public int Count; public int Requests;
            public RangeEnumerator GetEnumerator() { Requests++; return new RangeEnumerator { Next=Start, End=Start+Count }; }
            public RangeEnumerator GetEnumerator(int unused) => default;
        }
        struct RangeEnumerator {
            public int Next; public int End;
            public bool MoveNext() { if(Next>=End)return false;Next++;return true; }
            public bool MoveNext(int unused) => false;
            public readonly int Current => Next-1;
        }
        class Box { public Range Values; }
        """;

    public static IEnumerable<object[]> Values()
    {
        yield return ["sum", "int sum=0;foreach(var n in new Range{Start=3,Count=4})sum+=n;return sum;", 18];
        yield return ["empty", "int sum=0;foreach(var n in new Range())sum+=n;return sum;", 0];
        yield return ["break", "int sum=0;foreach(int n in new Range{Start=3,Count=4}){sum+=n;break;}return sum;", 3];
        yield return ["continue", "int sum=0;foreach(var n in new Range{Start=3,Count=4}){if(n==4)continue;sum+=n;}return sum;", 14];
        yield return ["return", "foreach(var n in new Range{Start=3,Count=4})return n;return 0;", 3];
        yield return ["nested", "int sum=0;foreach(var n in new Range{Count=3})foreach(var m in new Range{Count=2})sum+=n+m;return sum;", 9];
        yield return ["siblings", "int sum=0;foreach(var n in new Range{Count=3})sum+=n;foreach(var n in new Range{Count=3})sum+=n;return sum;", 6];
        yield return ["source_storage", "Range r=new(){Count=3};int sum=0;foreach(var n in r){sum+=n;r.Count=7;}return sum+r.Requests+r.Count;", 11];
        yield return ["field_storage", "Box b=new(){Values=new Range{Count=3}};int sum=0;foreach(var n in b.Values)sum+=n;return sum+b.Values.Requests;", 4];
        yield return ["source_once", "int calls=0;int sum=0;foreach(var n in Once(ref calls))sum+=n;return sum+calls;", 4];
        yield return ["out_header", "int sum=0;foreach(var n in Out(out int calls))sum+=n+calls;return sum;", 9];
    }

    private static string Source(string body) => RangeTypes + """
        static class Program {
            static Range Once(ref int calls){calls++;return new Range{Count=3};}
            static Range Out(out int calls){calls=2;return new Range{Count=3};}
            public static int Main(){
        """ + body + "}}";

    [Theory] [MemberData(nameof(Values))]
    public void Pattern_values_match_csharp(string name, string body, int expected)
    {
        _ = name;
        Check(Source(body), expected);
    }

    [Theory]
    [InlineData("struct E{int i;public bool MoveNext(){i++;return i<=3;}public int Current{get;private set;}public E(){i=0;Current=7;}}", "foreach(var n in new R())sum+=n;", 21)]
    [InlineData("struct E{int i;public bool MoveNext(){i++;return i<=3;}public int Current{get{i++;return i;}}}", "foreach(var n in new R())sum+=n;", 6)]
    [InlineData("struct E{int i;public bool MoveNext(){i++;return i<=3;}public readonly (int,int) Current=>(i,i*10);}", "foreach(var(a,b) in new R())sum+=a+b;", 66)]
    [InlineData("struct E{int i;public bool MoveNext(){i++;return i<=3;}public readonly Pair Current=>new Pair{Value=i};}struct Pair{public int Value;public readonly void Deconstruct(out int a,out int b){a=Value;b=Value*10;}}", "foreach(var(a,b) in new R())sum+=a+b;", 66)]
    public void Current_getters_and_existing_deconstruction_are_reused(string types, string loop, int expected)
    {
        Check("struct R{public E GetEnumerator()=>new E();}" + types + "static class Program{public static int Main(){int sum=0;" + loop + "return sum;}}", expected);
    }

    [Fact]
    public void Generic_owners_and_open_function_bodies_keep_static_calls()
    {
        const string source = """
            struct Repeat<T> where T:unmanaged{public T Value;public Repeater<T> GetEnumerator()=>new Repeater<T>{Value=Value};}
            struct Repeater<T> where T:unmanaged{public T Value;int i;public bool MoveNext(){i++;return i<=3;}public readonly T Current=>Value;}
            static class Program{
                static int Count<T>(Repeat<T> values)where T:unmanaged{int count=0;foreach(var value in values)count++;return count;}
                public static int Main(){Repeat<int> values=new(){Value=7};int sum=0;foreach(var value in values)sum+=value;return sum+Count(values);}
            }
            """;
        Check(source, 24);
    }

    private const string ResourceTypes = """
        using System;
        struct R{public int Count;public E GetEnumerator()=>new E{Count=Count};}
        class E:IDisposable{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public Item Current=>new Item{Value=i};public void Dispose(){Console.Write("E");}}
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        static class Program{public static int Main(){
        """;

    [Theory]
    [InlineData("int sum=0;foreach(var item in new R{Count=3})sum+=item.Value;return sum;", 6, "123E", 4)]
    [InlineData("foreach(var item in new R{Count=3}){break;}return 0;", 0, "1E", 2)]
    [InlineData("foreach(var item in new R{Count=3}){if(item.Value<3)continue;}return 0;", 0, "123E", 4)]
    [InlineData("foreach(var item in new R{Count=3})return item.Value;return 0;", 1, "1E", 2)]
    [InlineData("foreach(var item in new R{Count=0}){}return 0;", 0, "E", 1)]
    public void Owning_current_and_enumerator_use_normal_scope_cleanup(string body, int expected, string output, int allocations)
    {
        var compilation = FrontendTests.Compile(ResourceTypes + body + "}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("foreach(var n in new Range{Count=3})n++;return 0;", "SHP3006")]
    [InlineData("foreach(var n in new Range{Count=3}){ref int r=ref n;}return 0;", "SHP3006")]
    [InlineData("foreach(ref var n in new Range{Count=3}){}return 0;", "SHP3017")]
    [InlineData("foreach(long n in new Range{Count=3}){}return 0;", "SHP1004")]
    [InlineData("int n=0;foreach(var n in new Range()){}return 0;", "SHP1003")]
    [InlineData("foreach(var n in new Range()){}return n;", "SHP1002")]
    [InlineData("Range r=new();foreach(var n in Out(out int calls)){}return calls;", "SHP1002")]
    public void Loop_bindings_preserve_existing_restrictions(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("struct R{}", "struct E{public bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{internal E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{public static E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{public E GetEnumerator(int count=0)=>new E();}", "struct E{public bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{public int GetEnumerator()=>0;}", "struct E{public bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public int MoveNext()=>0;public int Current=>0;}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public static bool MoveNext()=>false;public int Current=>0;}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;public int Current;}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;internal int Current=>0;}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;public int Current{set{}}}")]
    [InlineData("struct R{public E GetEnumerator()=>new E();}", "struct E{public bool MoveNext()=>false;public System.ReadOnlySpan<int> Current=>System.ReadOnlySpan<int>.Empty;}")]
    public void Unsupported_pattern_shapes_are_diagnosed(string range, string enumerator)
        => Reject(range + enumerator + "static class Program{public static int Main(){foreach(var n in new R()){}return 0;}}", "SHP3017");

    [Fact]
    public void Mutable_get_enumerator_cannot_borrow_a_readonly_source()
        => Reject(Source("return 0;") + "static class Other{public static int Read(in Range r){foreach(var n in r){}return 0;}}", "SHP3006");

    [Fact]
    public void Owning_elements_still_cannot_be_consumed_twice()
        => Reject(ResourceTypes + "foreach(var item in new R{Count=1}){Item moved=item;Item again=item;}return 0;}}", "OWN2001");

    [Fact]
    public void Copy_pattern_iteration_needs_no_heap_storage()
    {
        var compilation = FrontendTests.Compile(Source("int sum=0;foreach(var n in new Range{Count=4})sum+=n;return sum;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(6, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
    }

    [Fact]
    public void Owning_tuple_current_reuses_deconstruction_cleanup()
    {
        var source = ResourceTypes.Replace("public Item Current=>new Item{Value=i};", "public (Item,int) Current=>(new Item{Value=i},i);") +
            "int sum=0;foreach(var(item,tag) in new R{Count=3})sum+=item.Value+tag;return sum;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(12, result.ExitCode);
        Assert.Equal("123E", result.StandardOutput);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(4, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Temporary_class_source_outlives_the_enumerator()
    {
        var source = ResourceTypes.Replace("struct R{public int Count;public E GetEnumerator()=>new E{Count=Count};}",
            "class R:IDisposable{public int Count;public E GetEnumerator()=>new E{Count=Count};public void Dispose(){Console.Write(\"R\");}}") +
            "foreach(var item in new R{Count=2}){}return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal("12ER", result.StandardOutput);
        Assert.Equal(4, result.AllocationCount);
        Assert.Equal(4, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Readonly_get_enumerator_accepts_a_shared_source()
    {
        var source = Source("Range r=new(){Count=3};return Read(in r);").Replace("public RangeEnumerator GetEnumerator()", "public readonly RangeEnumerator GetEnumerator()")
            .Replace("Requests++; return", "return").Replace("public static int Main()", "static int Read(in Range r){int sum=0;foreach(var n in r)sum+=n;return sum;}public static int Main()");
        Check(source, 3);
    }

    [Fact]
    public void Owning_auto_property_cannot_be_implicitly_moved_from_the_enumerator()
        => Reject("class Item{public int Value;}struct R{public E GetEnumerator()=>new E();}struct E{public Item Current{get;}public E(){Current=new Item();}public bool MoveNext()=>false;}static class Program{public static int Main(){foreach(var n in new R()){}return 0;}}", "SHP3017");

    private static void Check(string source, int expected)
    {
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_pattern_iteration_preserves_state_and_owned_cleanup(bool optimize)
    {
        var source = ResourceTypes.Replace("static class Program", RangeTypes + "static class Program");
        var compilation = FrontendTests.Compile(source + "int sum=0;foreach(var n in new Range{Count=4})sum+=n;foreach(var item in new R{Count=3}){if(item.Value==2)continue;sum+=item.Value;}Console.Write(sum);return 0;}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pattern-iteration.exe"), optimize: optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, []);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("123E10", result.StandardOutput);
    }
}
