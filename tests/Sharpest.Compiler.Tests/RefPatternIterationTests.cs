using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class RefPatternIterationTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices{
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}
        }
        """;
    private const string Types = """
        interface ISource<E>{E GetEnumerator();}
        interface ICursor<T>{bool MoveNext();[BorrowedFrom("this")]ref T Current{get;}}
        struct Values:ISource<Cursor>{
            public int[] Data;
            public Cursor GetEnumerator(){int[] moved=Data;Data=new int[0];return new Cursor{Data=moved};}
        }
        struct Cursor:ICursor<int>{
            public int[] Data;int next;
            public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}
            public ref int Current=>ref Data[next-1];
        }
        interface IReadCursor<T>{bool MoveNext();[BorrowedFrom("this")]ref readonly T Current{get;}}
        struct ReadValues:ISource<ReadCursor>{
            public int[] Data;
            public ReadCursor GetEnumerator(){int[] moved=Data;Data=new int[0];return new ReadCursor{Data=moved};}
        }
        struct ReadCursor:IReadCursor<int>{
            public int[] Data;int next;
            public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}
            public readonly ref readonly int Current=>ref Data[next-1];
        }
        """;
    private const string Methods = """
        static Values Build()=>new Values{Data=new int[]{1,2,3}};
        static int Read(in int value)=>value;
        static int Modify<S,E>(ref S source)where S:ISource<E>where E:ICursor<int>{int sum=0;foreach(ref var item in source){item+=10;sum+=item;}return sum;}
        static int Sum<S,E>(ref S source)where S:ISource<E>where E:ICursor<int>{int sum=0;foreach(ref readonly var item in source)sum+=item;return sum;}
        static int ReadSum<S,E>(ref S source)where S:ISource<E>where E:IReadCursor<int>{int sum=0;foreach(ref readonly var item in source)sum+=item;return sum;}
        """;
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;using Sharpest.CompilerServices;" + Types + types + "static class Program{public static int Main(){" + body + "}" + Methods + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["copy_read", "int sum=0;foreach(var item in Build())sum+=item;return sum;", 6, 1];
        yield return ["copy_snapshot", "int sum=0;foreach(var item in Build()){int copy=item;copy++;sum+=copy;}return sum;", 9, 1];
        yield return ["ref_write", "int sum=0;foreach(ref var item in Build()){item+=10;sum+=item;}return sum;", 36, 1];
        yield return ["explicit_ref_type", "int sum=0;foreach(ref int item in Build()){item++;sum+=item;}return sum;", 9, 1];
        yield return ["readonly_header", "int sum=0;foreach(ref readonly var item in Build())sum+=Read(in item);return sum;", 6, 1];
        yield return ["readonly_current_value", "ReadValues source=new(){Data=new int[]{1,2,3}};int sum=0;foreach(var item in source)sum+=item;return sum;", 6, 1];
        yield return ["readonly_current_ref", "ReadValues source=new(){Data=new int[]{1,2,3}};int sum=0;foreach(ref readonly int item in source)sum+=item;return sum;", 6, 1];
        yield return ["break", "int sum=0;foreach(ref var item in Build()){item+=10;sum+=item;break;}return sum;", 11, 1];
        yield return ["continue", "int sum=0;foreach(ref var item in Build()){if(item==2)continue;item+=10;sum+=item;}return sum;", 24, 1];
        yield return ["return", "foreach(ref var item in Build())return item;return 0;", 1, 1];
        yield return ["empty", "foreach(ref var item in new Values{Data=new int[0]})return 1;return 0;", 0, 0];
        yield return ["nested", "int sum=0;foreach(ref var item in Build())foreach(ref var other in new Values{Data=new int[]{4,5}}){other+=item;sum+=other;}return sum;", 39, 4];
        yield return ["alias", "int sum=0;foreach(ref var item in Build()){ref int other=ref item;other++;sum+=item;}return sum;", 9, 1];
        yield return ["generic_write", "Values source=Build();return Modify<Values,Cursor>(ref source);", 36, 1];
        yield return ["generic_readonly", "Values source=Build();return Sum<Values,Cursor>(ref source);", 6, 1];
        yield return ["generic_readonly_current", "ReadValues source=new(){Data=new int[]{1,2,3}};return ReadSum<ReadValues,ReadCursor>(ref source);", 6, 1];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reference_patterns_match_csharp_values_and_resources(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private const string OwnedTypes = """
        class Leaf{public int Value;}
        struct OwnedValues{
            public Leaf[] Data;
            public OwnedCursor GetEnumerator(){Leaf[] moved=Data;Data=new Leaf[0];return new OwnedCursor{Data=moved};}
        }
        struct OwnedCursor{
            public Leaf[] Data;int next;
            public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}
            public ref Leaf Current=>ref Data[next-1];
        }
        """;
    private const string OwnedMethods = """
        static OwnedValues Owned()=>new OwnedValues{Data=new Leaf[]{new(){Value=1},new(){Value=2},new(){Value=3}}};
        static int Take(Leaf value)=>value.Value;
        static Leaf Replace(ref Leaf slot){Leaf old=slot;slot=new Leaf{Value=9};return old;}
        """;

    [Theory]
    [InlineData("int sum=0;foreach(var item in Owned())sum+=item.Value;return sum;", 6, 4)]
    [InlineData("int sum=0;foreach(ref readonly var item in Owned())sum+=item.Value;return sum;", 6, 4)]
    [InlineData("int sum=0;foreach(ref var item in Owned()){item.Value+=10;sum+=item.Value;}return sum;", 36, 4)]
    [InlineData("int sum=0;foreach(ref var item in Owned()){Leaf old=Replace(ref item);sum+=old.Value;}return sum;", 6, 7)]
    [InlineData("foreach(var item in Owned()){break;}return 0;", 0, 4)]
    [InlineData("foreach(ref var item in Owned()){if(item.Value<3)continue;return item.Value;}return 0;", 3, 4)]
    public void Owning_reference_elements_remain_in_the_enumerator(string body, int expected, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body, OwnedTypes, OwnedMethods));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("foreach(var item in Build())item++;return 0;", "SHP3006")]
    [InlineData("foreach(ref readonly var item in Build())item++;return 0;", "SHP3006")]
    [InlineData("ReadValues source=new(){Data=new int[]{1}};foreach(ref var item in source){}return 0;", "SHP3006")]
    [InlineData("ReadValues source=new(){Data=new int[]{1}};foreach(ref readonly var item in source){ref int other=ref item;}return 0;", "SHP3006")]
    [InlineData("foreach(ref long item in Build()){}return 0;", "SHP1004")]
    public void Invalid_reference_permissions_are_rejected(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("foreach(var item in Owned())item.Value++;return 0;", "SHP3006")]
    [InlineData("foreach(var item in Owned())Take(item);return 0;", "SHP3014")]
    [InlineData("foreach(ref readonly var item in Owned())Replace(ref item);return 0;", "SHP3006")]
    [InlineData("foreach(ref var item in Owned()){Leaf moved=item;}return 0;", "SHP3014")]
    public void Owning_elements_cannot_be_moved_or_written_through_shared_iteration(string body, string code)
        => Reject(Source(body, OwnedTypes, OwnedMethods), code);

    [Fact]
    public void Referenced_owning_tuple_deconstruction_keeps_the_original_children_owned()
    {
        const string types = """
            struct PairValues{public (int,Leaf)[] Data;public PairCursor GetEnumerator(){var moved=Data;Data=new (int,Leaf)[0];return new PairCursor{Data=moved};}}
            struct PairCursor{public (int,Leaf)[] Data;int i;public bool MoveNext(){if(i>=Data.Length)return false;i++;return true;}public ref (int,Leaf) Current=>ref Data[i-1];}
            """;
        var compilation = FrontendTests.Compile(Source("PairValues values=new(){Data=new (int,Leaf)[]{(1,new(){Value=2}),(3,new(){Value=4})}};int sum=0;foreach(var(tag,child) in values)sum+=tag+child.Value;return sum;", OwnedTypes + types, OwnedMethods));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(10, result.ExitCode);
        Assert.Equal(3, result.AllocationCount);
        Assert.Equal(3, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Referenced_copy_values_reuse_method_deconstruction()
    {
        const string types = """
            struct Pair{public int Value;public readonly void Deconstruct(out int a,out int b){a=Value;b=Value+1;}}
            struct PairValues{public Pair[] Data;public PairCursor GetEnumerator(){var moved=Data;Data=new Pair[0];return new PairCursor{Data=moved};}}
            struct PairCursor{public Pair[] Data;int i;public bool MoveNext(){if(i>=Data.Length)return false;i++;return true;}public ref Pair Current=>ref Data[i-1];}
            """;
        var source = Source("PairValues values=new(){Data=new Pair[]{new(){Value=1},new(){Value=3}}};int sum=0;foreach(var(a,b) in values)sum+=a+b;return sum;", types);
        Assert.Equal(10, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(10, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Generic_reference_current_preserves_the_element_type()
    {
        const string types = """
            struct GenericValues<T>:ISource<GenericCursor<T>>where T:unmanaged{public T[] Data;public GenericCursor<T> GetEnumerator(){var moved=Data;Data=new T[0];return new GenericCursor<T>{Data=moved};}}
            struct GenericCursor<T>:ICursor<T>where T:unmanaged{public T[] Data;int i;public bool MoveNext(){if(i>=Data.Length)return false;i++;return true;}public ref T Current=>ref Data[i-1];}
            """;
        const string method = "static T Set<S,E,T>(ref S input,T replacement)where S:ISource<E>where E:ICursor<T>where T:unmanaged{T last=default;foreach(ref T item in input){item=replacement;last=item;}return last;}";
        var source = Source("GenericValues<int> values=new(){Data=new int[]{1,2,3}};return Set<GenericValues<int>,GenericCursor<int>,int>(ref values,7);", types, method);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static ref int Bad(Values source,ref int fallback){foreach(ref var item in source)return ref item;return ref fallback;}", "SHP3010")]
    [InlineData("static ref readonly int Bad(Values source,in int fallback){foreach(ref readonly var item in source)return ref item;return ref fallback;}", "SHP3010")]
    [InlineData("static int Bad<S,E>(ref S source)where S:ISource<E>where E:IReadCursor<int>{foreach(ref var item in source)item++;return 0;}", "SHP3006")]
    [InlineData("static T Bad<S,E,T>(ref S input)where S:ISource<E>where E:ICursor<T>where T:new(){foreach(var item in input)return item;return new T();}", "SHP3014")]
    public void Unused_functions_still_check_escape_and_contract_permissions(string method, string code)
        => Reject(Source("return 0;", methods: method), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, value => value.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    private const string ClassTypes = """
        struct ClassValues:ISource<ClassCursor>{
            public int[] Data;
            public ClassCursor GetEnumerator(){int[] moved=Data;Data=new int[0];return new ClassCursor{Data=moved};}
        }
        class ClassCursor:ICursor<int>,IDisposable{
            public int[] Data;int next;
            public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}
            public ref int Current=>ref Data[next-1];
            public void Dispose(){foreach(var value in Data)Console.Write(value);}
        }
        """;

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Class_disposer_observes_writes_to_the_actual_elements(bool trackReads)
    {
        var types = trackReads ? ClassTypes.Replace("public int[] Data;int next;", "public int[] Data;int next;int reads;")
            .Replace("public ref int Current=>ref Data[next-1];", "public ref int Current{get{reads++;return ref Data[next-1];}}")
            .Replace("public void Dispose(){", "public void Dispose(){Console.Write(reads);") : ClassTypes;
        var source = Source("ClassValues source=new(){Data=new int[]{1,2,3}};return Modify<ClassValues,ClassCursor>(ref source);", types);
        using var output = new StringWriter();
        Assert.Equal(36, CSharpDifferentialTests.ExecuteCSharp(source + Attributes, output: output));
        Assert.Equal(trackReads ? "3111213" : "111213", output.ToString());
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(36, result.ExitCode);
        Assert.Equal(output.ToString(), result.StandardOutput);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_reference_patterns_keep_struct_state_and_heap_element_addresses(bool optimize)
    {
        var source = Source("Values source=Build();int sum=Modify<Values,Cursor>(ref source);ClassValues other=new(){Data=new int[]{1,2,3}};sum+=Modify<ClassValues,ClassCursor>(ref other);Console.Write(sum);return 0;", ClassTypes);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "ref-pattern.exe"), optimize: optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("11121372", result.StandardOutput);
    }
}
