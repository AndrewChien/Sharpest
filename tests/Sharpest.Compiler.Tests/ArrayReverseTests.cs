using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayReverseTests
{
    private static string Source(string body, string methods = "", string types = "", string imports = "using System;") =>
        imports + "class Leaf{public int Value;}struct Owned{public Leaf Item;public int Code;}struct Empty{}" + types +
        "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "", string imports = "using System;") =>
        [name, Source(body, methods, types, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("whole_inferred", "int[] values={1,2,7};Array.Reverse(values);return values[0]==7&&values[1]==2&&values[2]==1?7:0;");
        yield return Case("explicit", "byte[] values={1,7};Array.Reverse<byte>(values);return values[0];");
        yield return Case("range", "int[] values={1,2,3,7,9};Array.Reverse(values,1,3);return values[0]==1&&values[1]==7&&values[2]==3&&values[3]==2&&values[4]==9?7:0;");
        yield return Case("empty", "Leaf[] values=Array.Empty<Leaf>();Array.Reverse(values);Array.Reverse(values,0,0);return values.Length==0?7:0;", 0);
        yield return Case("end_zero", "int[] values={1,7};Array.Reverse(values,values.Length,0);Array.Reverse(values,1,1);return values[1];");
        yield return Case("owned", "Leaf[] values={new(){Value=1},new(){Value=7}};Array.Reverse(values);return values[0].Value;", 3);
        yield return Case("owned_struct", "Owned[] values={new(){Item=new(){Value=1},Code=10},new(){Item=new(){Value=7},Code=70}};Array.Reverse(values,0,2);return values[0].Item.Value==7&&values[0].Code==70&&values[1].Code==10?7:0;", 3);
        yield return Case("jagged", "int[][] values={new int[]{1},new int[]{7,9}};Array.Reverse(values);return values[0].Length==2&&values[0][0]==7&&values[1][0]==1?7:0;", 3);
        yield return Case("row", "int[][] values={new int[]{1,7},new int[]{9}};Array.Reverse(values[0]);return values[0][0]==7&&values[1][0]==9?7:0;", 3);
        yield return Case("string", "string[] values={$\"{1}\",$\"{7}\"};Array.Reverse(values);return values[0]==\"7\"&&values[1]==\"1\"?7:0;", 3);
        yield return Case("bool", "bool[] values={true,false,false};Array.Reverse(values);return !values[0]&&!values[1]&&values[2]?7:0;");
        yield return Case("delegate", "Func<int>[] values={static()=>1,static()=>7};Array.Reverse(values);return values[0]();");
        yield return Case("zero_size", "Empty[] values=new Empty[3];Array.Reverse(values);Array.Reverse(values,1,2);return values.Length==3?7:0;", 0);
        yield return Case("generic", "Leaf[] values={new(){Value=1},new(){Value=7}};Flip(ref values);return values[0].Value;", 3,
            "static void Flip<T>(ref T[] values){Array.Reverse(values);Array.Reverse<T>(length:0,array:values,index:values.Length);}");
        yield return Case("read_argument", "int[] values={1,7};Array.Reverse(values,0,Size(in values));return values[0];", methods: "static int Size(in int[] values)=>values.Length;");
        yield return Case("named_snapshot", "int[] values={1,2,7};int length=2;Array.Reverse(length:length,array:values,index:length=1);return length==1&&values[0]==1&&values[1]==7&&values[2]==2?7:0;");
        const string trace = "static ref int[] Once(ref int[] values,ref int trace){trace=trace*10+2;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("array_first", "int[] values={1,7};int trace=0;Array.Reverse(Once(ref values,ref trace),Arg(ref trace,3,0),Arg(ref trace,4,2));return trace==234&&values[0]==7?7:0;", methods: trace);
        yield return Case("array_middle", "int[] values={1,7};int trace=0;Array.Reverse(length:Arg(ref trace,1,2),array:Once(ref values,ref trace),index:Arg(ref trace,3,0));return trace==123&&values[0]==7?7:0;", methods: trace);
        yield return Case("array_last", "int[] values={1,7};int trace=0;Array.Reverse(index:Arg(ref trace,3,0),length:Arg(ref trace,4,2),array:Once(ref values,ref trace));return trace==342&&values[0]==7?7:0;", methods: trace);
        yield return Case("change_before_borrow", "int[] values={1,2};Array.Reverse(index:Change(ref values),array:values,length:2);return values[0];", methods: "static int Change(ref int[] values){values[1]=7;return 0;}");
        yield return Case("field", "Shelf shelf=new(){Values=new int[]{1,7}};Array.Reverse(shelf.Values);return shelf.Values[0];", 2, types: "class Shelf{public int[] Values;}");
        yield return Case("mutable_alias", "int[] values={1,7};ref int[] alias=ref values;Array.Reverse(alias);return values[0];");
        yield return Case("temporary", "Array.Reverse(Make());return 7;", 3, "static Leaf[] Make()=>new Leaf[]{new(){Value=1},new(){Value=7}};");
        yield return Case("move_after", "Leaf[] values={new(){Value=1},new(){Value=7}};Array.Reverse(values);Leaf[] moved=values;return moved[0].Value;", 3);
        yield return Case("collection_out_arguments", "int trace=0;Array.Reverse<int>([Next(out int first,ref trace),Next(out int second,ref trace)]);return trace==2&&first==1&&second==2?7:0;", methods: "static int Next(out int value,ref int trace){trace++;value=trace;return value;}");
        yield return Case("value_shadow", "Reader Array=default;return Array.Reverse(3);", 0, types: "struct Reader{public readonly int Reverse(int value)=>value+4;}");
        yield return Case("type_alias", "int[] values={1,7};A.Reverse(values);return values[0];", imports: "using A=System.Array;");
        yield return Case("namespace_alias", "int[] values={1,7};S.Array.Reverse(values);return values[0];", imports: "using S=System;");
        yield return Case("static_import", "int[] values={1,7};Reverse(values);return values[0];", imports: "using static System.Array;");
        yield return Case("global_qualified", "int[] values={1,7};global::System.Array.Reverse(values);return values[0];", imports: "");
        yield return Case("local_shadow", "int[] values={1};Array.Reverse(values);return 7;", types: "static class Array{public static void Reverse(int[] values){if(values.Length!=1){int zero=0;int fail=1/zero;}}}");
        yield return Case("system_shadow", "int[] values={1};System.Array.Reverse(values);return 7;", types: "namespace System{static class Array{public static void Reverse(int[] values){if(values.Length!=1){int zero=0;int fail=1/zero;}}}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reversal_matches_csharp_without_additional_allocations(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Array.Reverse(values,0);")]
    [InlineData("Array.Reverse(values,index:0,count:0);")]
    [InlineData("Array.Reverse(array:values,index:0,index:0);")]
    [InlineData("Array.Reverse(values,0,true);")]
    [InlineData("Array.Reverse<int,long>(values);")]
    [InlineData("Array.Reverse(ref values);")]
    [InlineData("Span<int> span=values;Array.Reverse(span);")]
    public void Unsupported_call_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};" + body + "return 0;"));
        Assert.False(compilation.Success);
    }

    [Theory]
    [InlineData("int[] moved=values;Array.Reverse(values);", "", "OWN2001")]
    [InlineData("ref readonly int[] alias=ref values;Array.Reverse(alias);", "", "SHP3006")]
    [InlineData("", "static void Bad(in int[] data){Array.Reverse(data,0,0);}", "SHP3006")]
    [InlineData("ref int first=ref values[0];Array.Reverse(values);first=3;", "", "OWN2002")]
    [InlineData("ref readonly int first=ref values[0];Array.Reverse(values,0,0);int read=first;", "", "OWN2002")]
    [InlineData("Span<int> view=values;Array.Reverse(values);int read=view[0];", "", "OWN2002")]
    [InlineData("Array.Reverse(values,Change(ref values),1);", "static int Change(ref int[] data){data[0]=1;return 0;}", "OWN2002")]
    [InlineData("Array.Reverse(values,0,Consume(values));", "static int Consume(int[] data)=>data.Length;", "OWN2002")]
    public void Borrow_and_move_rules_remain_enforced(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};" + body + "return 0;", methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("Action<int[]> flip=Array.Reverse;")]
    [InlineData("Action<int[]> flip=Array.Reverse<int>;")]
    [InlineData("Action<int[],int,int> flip=Array.Reverse<int>;")]
    [InlineData("Action<int[]> flip=new Action<int[]>(Array.Reverse<int>);")]
    public void Method_groups_cannot_silently_use_a_consuming_signature(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 7;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3058");
    }

    [Theory]
    [InlineData(-1,0,3)] [InlineData(0,-1,3)] [InlineData(4,0,3)]
    [InlineData(3,1,3)] [InlineData(1,int.MaxValue,3)] [InlineData(1,0,0)]
    public void Invalid_ranges_panic_after_all_arguments(int index, int length, int size)
    {
        var source = Source($"int[] values=new int[{size}];Array.Reverse(values,{index},{length});return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Argument_failure_precedes_range_validation()
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};Array.Reverse(values,-1,Divide(0));return 0;", "static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Theory]
    [InlineData("global using A=System.Array;", "A.Reverse(values)")]
    [InlineData("global using static System.Array;", "Reverse(values)")]
    public void Global_imports_work_across_files(string imports, string call)
    {
        var compilation = Compilation.Create([new SourceFile("imports.sp", imports),
            new SourceFile("main.sp", "static class Program{static int Main(){int[] values={1,7};" + call + ";return values[0];}}")]);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Reversed_owners_drop_in_their_new_order()
    {
        var compilation = FrontendTests.Compile(Source("Leaf[] values={new(){Value=1},new(){Value=7}};Array.Reverse(values);return values[0].Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(new[] { "drop:Leaf#3", "drop:Leaf#2" }, result.Events.Where(value => value.StartsWith("drop:Leaf#")));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_or_invalid_range(bool invalid)
    {
        var body = invalid ? "Empty[] zero=new Empty[2];Array.Reverse(zero,2,1);return 1;" : """
            Leaf[] values={new(){Value=1},new(){Value=2},new(){Value=7}};
            Array.Reverse(values);if(values[0].Value!=7||values[2].Value!=1)return 1;
            Flip(ref values,1,2);if(values[1].Value!=1||values[2].Value!=2)return 2;
            int[] data={1,2,7};int length=2;Array.Reverse(length:length,index:length=1,array:data);
            if(data[1]!=7||data[2]!=2||length!=1)return 3;
            Empty[] zero=new Empty[2];Array.Reverse(zero);Array.Reverse(zero,2,0);
            Leaf[] empty=Array.Empty<Leaf>();Array.Reverse(empty);return 7;
            """;
        var compilation = FrontendTests.Compile(Source(body, "static void Flip<T>(ref T[] data,int index,int length){Array.Reverse(length:length,array:data,index:index);}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"reverse.exe"), optimize: true);
        Assert.Equal(invalid ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
