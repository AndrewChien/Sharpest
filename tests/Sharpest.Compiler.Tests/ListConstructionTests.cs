using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListConstructionTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;using System.Runtime.InteropServices;class Leaf{public int Key;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, int resizes = 0, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations, resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("array_copy", "int[] source={1,7};List<int> copy=new(source);source[1]=9;return copy.Count==2&&copy.Capacity==2?copy[1]:0;");
        yield return Case("list_prefix", "List<int> source=new(9){1,7};List<int> copy=new(collection:source);source.Clear();return copy.Count==2&&copy.Capacity==2&&source.Capacity==9?copy[1]:0;");
        yield return Case("empty_source", "List<int> source=new();List<int> copy=new(source);return copy.Count==0&&copy.Capacity==0?7:0;", 0);
        yield return Case("reserved_empty", "List<int> source=new(9);List<int> copy=new(source);return copy.Count==0&&copy.Capacity==0?7:0;", 1);
        yield return Case("named_capacity", "List<int> copy=new(capacity:3){1,7};return copy.Count==2&&copy.Capacity==3?copy[1]:0;", 1);
        yield return Case("conditional_capacity", "int seed=3;List<int> copy=new(seed==3?7:9);return copy.Capacity;", 1);
        yield return Case("switch_capacity", "int seed=3;List<int> copy=new(seed switch{3=>7,_=>9});return copy.Capacity;", 1);
        yield return Case("small_capacity", "byte size=7;List<int> copy=new(size);return copy.Capacity;", 1);
        yield return Case("typed_default_capacity", "List<int> copy=new(capacity:default);return copy.Count==0&&copy.Capacity==0?7:0;", 0);
        yield return Case("member_capacity", "List<int> copy=new(){Capacity=3};return copy.Count==0&&copy.Capacity==3?7:0;", 1);
        yield return Case("owned_empty_capacity", "List<Leaf> copy=new(){Capacity=3};copy.Add(new(){Key=7});return copy[0].Key;");
        yield return Case("copy_then_capacity", "List<int> source=new(9){1,7};List<int> copy=new(source){Capacity=7};return source.Capacity==9&&copy.Capacity==7?copy[1]:0;", resizes: 1);
        yield return Case("copy_then_add", "int[] source={1,7};List<int> copy=new(source){9};return copy.Count==3&&copy.Capacity==4&&copy[2]==9?copy[1]:0;", resizes: 1);
        yield return Case("copy_then_complex_add", "int[] source={1,7};List<int> copy=new(source){{9}};return copy.Count==3&&copy.Capacity==4?copy[1]:0;", resizes: 1);
        yield return Case("index_then_capacity", "int[] source={1,7};List<int> copy=new(source){[0]=3,Capacity=7,[1]=9,[1]=7};return copy.Capacity==7&&source[0]==1&&copy[0]==3?copy[1]:0;", resizes: 1);
        yield return Case("index_value_snapshot", "int[] source={1,7};int index=0;List<int> copy=new(source){[index]=index=1};return copy[0]==1&&copy[1]==7&&index==1?7:0;");
        yield return Case("copy_tuple_names", "(int Old,bool On)[] source={(7,true)};List<(int Key,bool Active)> copy=new(source);return copy[0].Active?copy[0].Key:0;");
        yield return Case("nullable", "bool?[] source={true,null,false};List<bool?> copy=new(source);return copy[1] is null&&copy[2]==false?7:0;");
        yield return Case("nondefault_delegate", "Func<int>[] source={static()=>1,static()=>7};List<Func<int>> copy=new(source);return copy[1]();");
        yield return Case("wide_copy", "Row[] source={new(){Key=1,A=11,B=13,C=17,D=19},new(){Key=7,A=23,B=29,C=31,D=37}};List<Row> copy=new(source){[0]=new(){Key=9,A=2,B=3,C=5,D=7}};return source[0].Key==1&&copy[1].D==37?7:0;", types: "struct Row{public long Key,A,B,C,D;}");
        yield return Case("zero_size", "Unit[] source={new(),new()};List<Unit> copy=new(source){Capacity=7,[0]=new()};return copy.Count==2&&copy.Capacity==7?7:0;", 0, types: "struct Unit{}");
        yield return Case("in_generic", "int[] source={1,7};var copy=Copy(in source);source[1]=9;return copy[1];", methods: "static List<T> Copy<T>(in T[] source)where T:unmanaged=>new(source);");
        yield return Case("readonly_list", "List<int> source=new(9){1,7};ref readonly List<int> read=ref source;List<int> copy=new(read);return read.Count==2?copy[1]:0;");
        yield return Case("temporary", "var copy=new List<int>(Make()){[0]=3};return copy[1];", methods: "static List<int> Make()=>new(9){1,7};");
        yield return Case("discarded", "int[] source={1,7};new List<int>(source){[0]=3};return source[1];");
        yield return Case("source_can_change_after_copy", "List<int> source=new(9){1,7};List<int> copy=new(source){Clear(ref source)};return source.Count==0&&copy.Count==3?copy[1]:0;", resizes: 1, methods: "static int Clear(ref List<int> source){source.Clear();return 9;}");
        yield return Case("source_can_be_replaced_after_copy", "int[] source={1,7};List<int> copy=new(source){[0]=Replace(ref source)};return source[0]==9&&copy[1]==7?7:0;", 3, methods: "static int Replace(ref int[] source){source=new int[]{9};return 3;}");
        yield return Case("once_and_textual_order", "List<int> source=new(9){1,7};int trace=0;List<int> copy=new(Once(ref source,ref trace)){[Mark(ref trace,2,0)]=Mark(ref trace,3,3),Capacity=Mark(ref trace,4,7),[Mark(ref trace,5,1)]=Mark(ref trace,6,7)};return trace==123456&&copy.Capacity==7?copy[1]:0;", resizes: 1, methods: "static ref List<int> Once(ref List<int> source,ref int trace){trace=trace*10+1;return ref source;}static int Mark(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("source_assignment", "List<int> source=new(9){1,7};source=new(source){[0]=3};return source.Capacity==2?source[1]:0;");
        yield return Case("capacity_index_generic", "int[] source={1,7};var copy=Copy(in source,9);return copy.Capacity==9&&copy[0]==7?7:0;", resizes: 1, methods: "static List<T> Copy<T>(in T[] source,int capacity)where T:unmanaged=>new(source){Capacity=capacity,[0]=source[1]};");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Construction_matches_fixed_csharp_and_releases_independent_storage(string name, string source, int allocations, int resizes)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Span<int> source=stackalloc int[]{1,7};List<int> copy=new(source);source[1]=9;return copy[1];", 1)]
    [InlineData("int[] data={1,7};ReadOnlySpan<int> source=data;List<int> copy=new(collection:source.Slice(1));return copy[0];", 2)]
    [InlineData("List<int> copy=new([1,7]);return copy.Capacity==2?copy[1]:0;", 1)]
    public void Native_contiguous_source_forms_preserve_copy_and_borrow_contracts(string body, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf[] source=new Leaf[0];List<Leaf> copy=new(source);return 0;", "", "SHP3057")]
    [InlineData("return 0;", "static List<T> Bad<T>(in T[] source)=>new(source);", "SHP3057")]
    [InlineData("byte[] source={7};List<int> copy=new(source);return 0;", "", "SHP1004")]
    [InlineData("List<int> copy=new(default);return 0;", "", "SHP3054")]
    [InlineData("List<int> copy=new(collection:null);return 0;", "", "SHP3005")]
    [InlineData("List<int> copy=new(items:3);return 0;", "", "SHP3015")]
    [InlineData("List<int> copy=new(){Capacity=3,Capacity=7};return 0;", "", "SHP1003")]
    [InlineData("List<int> copy=new(){Count=3};return 0;", "", "SHP3015")]
    [InlineData("List<int> copy=new(){Capacity=true};return 0;", "", "SHP1004")]
    [InlineData("int[] source;List<int> copy=new(source);return 0;", "", "SHP2001")]
    [InlineData("int[] source={7};int[] moved=source;List<int> copy=new(source);return 0;", "", "OWN2001")]
    [InlineData("int[] source={7};ref int element=ref source[0];List<int> copy=new(source);return element;", "", "OWN2002")]
    public void Invalid_shapes_types_states_and_ownership_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<int> copy=new(){[0]=7};return 0;")]
    [InlineData("int[] source={7};List<int> copy=new(source){[1]=9};return 0;")]
    [InlineData("int[] source={1,7};List<int> copy=new(source){Capacity=1};return 0;")]
    public void Initializers_validate_live_count_and_capacity(string body)
    {
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(Source(body)));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    [Fact]
    public void Index_and_value_execute_before_the_setter_checks_bounds()
    {
        var source = Source("List<int> copy=new(){[-1]=Divide(0)};return 0;", "static int Divide(int value)=>1/value;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public async Task Native_copy_construction_and_initializers_preserve_values(bool optimize, bool invalid)
    {
        var source = Source(invalid ? "int[] source={7};List<int> copy=new(source){Capacity=0};return 1;" : """
            List<int> source=new(9){1,7};List<int> copy=new(source){[0]=Clear(ref source),Capacity=7,[1]=7};
            if(source.Count!=0||copy.Count!=2||copy.Capacity!=7||copy[0]!=3||copy[1]!=7)return 1;
            Func<int>[] readers={static()=>7};List<Func<int>> saved=new(readers){Capacity=3};if(saved[0]()!=7)return 2;
            Span<int> stack=stackalloc int[]{1,7};List<int> fromStack=new(stack){[0]=9};if(stack[0]!=1||fromStack[1]!=7)return 3;
            bool?[] flags={true,null,false};List<bool?> nullable=new(flags);if(nullable[1] is not null||nullable[2].Value)return 4;
            List<Unit> units=new(int.MaxValue){new(),new()};List<Unit> zeros=new(units){Capacity=int.MaxValue,[0]=new()};
            if(zeros.Count!=2||zeros.Capacity!=int.MaxValue)return 5;return 7;
            """, "static int Clear(ref List<int> source){source.Clear();return 3;}", "struct Unit{}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "construction.exe"), optimize);
        Assert.Equal(invalid ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
