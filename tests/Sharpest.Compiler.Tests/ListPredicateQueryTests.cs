using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListPredicateQueryTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Point{public int Value;}struct Empty{}enum E{A,B}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""
                List<{{type}}> values=new(9){ ({{type}})1, ({{type}})7, ({{type}})3, ({{type}})7 };
                return values.FindIndex(static value=>value==7)==1&&values.FindIndex(2,static value=>value==7)==3&&
                    values.FindIndex(2,1,static value=>value==7)==-1&&values.Exists(static value=>value==7)&&
                    values.TrueForAll(static value=>value>0)&&values.Count==4&&values.Capacity==9&&values[1]==7?7:0;
                """);
        yield return Case("bool", "List<bool> values=new(7){false,true,false};return values.FindIndex(static value=>value)==1&&values.Exists(static value=>value)&&!values.TrueForAll(static value=>value)?7:0;");
        yield return Case("empty", "List<int> values=new();return values.FindIndex(static value=>1/value>0)==-1&&!values.Exists(static value=>1/value>0)&&values.TrueForAll(static value=>1/value>0)?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(7);return values.FindIndex(0,static value=>1/value>0)==-1&&values.FindIndex(0,0,static value=>1/value>0)==-1&&!values.Exists(static value=>true)&&values.TrueForAll(static value=>false)&&values.Capacity==7?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(7){0};values.Clear();return values.FindIndex(static value=>1/value>0)==-1&&!values.Exists(static value=>1/value>0)&&values.TrueForAll(static value=>1/value>0)?7:0;");
        yield return Case("removed_prefix", "List<int> values=new(7){1,0};values.RemoveAt(1);return values.FindIndex(static value=>value==0)==-1&&!values.Exists(static value=>value==0)&&values.TrueForAll(static value=>1/value>0)?7:0;");
        yield return Case("end_and_zero_ranges", "List<int> values=new(){0,7,0};return values.FindIndex(3,static value=>1/value>0)==-1&&values.FindIndex(3,0,static value=>1/value>0)==-1&&values.FindIndex(1,0,static value=>1/value>0)==-1?7:0;");
        yield return Case("range_absolute_index", "List<int> values=new(){7,0,7,7};return values.FindIndex(2,1,static value=>value==7)==2&&values.FindIndex(3,1,static value=>value==7)==3?7:0;");
        yield return Case("no_match", "List<int> values=new(){1,3,5};return values.FindIndex(static value=>value==7)==-1&&!values.Exists(static value=>value==7)&&!values.TrueForAll(static value=>value==7)?7:0;");
        yield return Case("short_circuit_index", "List<int> values=new(){7,0};return values.FindIndex(static value=>value==7||1/value>0)==0?7:0;");
        yield return Case("short_circuit_exists", "List<int> values=new(){7,0};return values.Exists(static value=>value==7||1/value>0)?7:0;");
        yield return Case("short_circuit_all", "List<int> values=new(){7,0};return !values.TrueForAll(static value=>value!=7&&1/value>0)?7:0;");
        yield return Case("call_count_index", "List<int> values=new(){1,3,2,0};return values.FindIndex(Check)==2?7:0;", 4, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("call_count_exists", "List<int> values=new(){1,3,2,0};return values.Exists(Check)?7:0;", 4, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("call_count_all", "List<int> values=new(){1,3,2,0};return !values.TrueForAll(Check)?7:0;", 4, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2!=0;}");
        yield return Case("readonly", "List<int> values=new(){7};return Read(in values)&&values.Count==1?7:0;", methods:
            "static bool Read(in List<int> values)=>values.Exists(static value=>value==7)&&values.TrueForAll(static value=>value==7)&&values.FindIndex(static value=>value==7)==0;");
        yield return Case("ref_readonly", "List<int> values=new(){7};ref readonly List<int> alias=ref values;return alias.Exists(static value=>value==7)&&alias.FindIndex(static value=>value==7)==0?7:0;");
        yield return Case("shared_alias", "List<int> values=new(){7};ref readonly List<int> alias=ref values;bool found=values.Exists(static value=>value==7);return found&&alias.Count==1?7:0;");
        yield return Case("released_view", "List<int> values=new(){7};ReadOnlySpan<int> view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);int first=view[0];return first==7&&values.Exists(static value=>value==7)?7:0;");
        yield return Case("predicate_variable", "List<int> values=new(){7};Predicate<int> match=static value=>value==7;return values.FindIndex(match:match)==0&&values.Exists(match:match)&&values.TrueForAll(match:match)?7:0;");
        yield return Case("method_group", "List<int> values=new(){1,7};return values.FindIndex(Match)==1&&values.Exists(Match)?7:0;", methods: "static bool Match(int value)=>value==7;");
        yield return Case("unmanaged_generic", "List<short> values=new(){1,7};return Locate(in values,static value=>value==7)==1?7:0;", methods:
            "static int Locate<T>(in List<T> values,Predicate<T> match)where T:unmanaged=>values.FindIndex(match);");
        yield return Case("receiver_and_factory_once", "List<int> values=new(){7};int trace=0;return Once(ref values,ref trace).Exists(Build(ref trace))&&trace==12?7:0;", methods:
            "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Predicate<int> Build(ref int trace){trace=trace*10+2;return static value=>value==7;}");
        yield return Case("empty_factory", "List<int> values=new();int calls=0;return values.TrueForAll(Build(ref calls))&&calls==1?7:0;", 0, methods:
            "static Predicate<int> Build(ref int calls){calls++;return static value=>false;}");
        yield return Case("shared_factory", "List<int> values=new(){7};return values.Exists(Select(in values))?7:0;", methods:
            "static Predicate<int> Select(in List<int> values)=>values.Count==1?Yes:No;static bool Yes(int value)=>true;static bool No(int value)=>false;");
        yield return Case("output_argument_order", "List<int> values=new(){0,7};return values.FindIndex(match:Build(out var start),startIndex:start,count:1)==1?7:0;", methods:
            "static Predicate<int> Build(out int start){start=1;return static value=>value==7;}");
        foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
        {
            string[] arguments = ["startIndex:Mark(ref trace,1)", "count:Mark(ref trace,2)", "match:Build(ref trace)"];
            var trace = order.Aggregate(0, (value, next) => value * 10 + next + 1);
            yield return Case("named_" + trace, "List<int> values=new(){0,7,7,0};int trace=0;int index=values.FindIndex(" +
                string.Join(",", order.Select(position => arguments[position])) + $");return index==1&&trace=={trace}?7:0;", methods:
                "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}static Predicate<int> Build(ref int trace){trace=trace*10+3;return static value=>value==7;}");
        }
        yield return Case("temporary", "return Make().FindIndex(static value=>value==7)==1?7:0;", methods: "static List<int> Make()=>new(){1,7};");
        yield return Case("move_and_mutate_after", "List<int> values=new(){7};bool found=values.Exists(static value=>value==7);values.RemoveAt(0);List<int> moved=values;return found&&moved.Count==0?7:0;");
        yield return Case("ignored", "List<int> values=new(){7};values.Exists(static value=>true);values.TrueForAll(static value=>false);values.FindIndex(static value=>true);return values.Count==1?7:0;");
        yield return Case("point_copy", "List<Point> values=new(){new(){Value=7}};return values.Exists(static value=>{value.Value=99;return true;})&&values[0].Value==7?7:0;");
        yield return Case("tuple", "List<(int id,bool active)> values=new(){(1,false),(7,true)};return values.FindIndex(static value=>value.active)==1&&values.TrueForAll(static value=>value.id>0)?7:0;");
        yield return Case("nullable", "List<int?> values=new(){null,7};return values.FindIndex(static value=>value.HasValue)==1&&values.Exists(static value=>value==7)?7:0;");
        yield return Case("enum", "List<E> values=new(){E.A,E.B};return values.FindIndex(static value=>value==E.B)==1?7:0;");
        yield return Case("zero_size", "List<Empty> values=new(7){new(),new()};return values.FindIndex(static value=>true)==0&&values.Exists(static value=>true)&&values.TrueForAll(static value=>true)?7:0;", 0);
        yield return Case("user_methods", "Other other=default;return other.FindIndex(7)==7&&other.Exists(7)&&other.TrueForAll(7)?7:0;", 0, types:
            "struct Other{public readonly int FindIndex(int value)=>value;public readonly bool Exists(int value)=>value==7;public readonly bool TrueForAll(int value)=>value==7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Readonly_queries_match_fixed_csharp_and_preserve_resources(string name, string source, int allocations)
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
    [InlineData("values.FindIndex();", "SHP3015")]
    [InlineData("values.Exists(0,static value=>true);", "SHP3015")]
    [InlineData("values.TrueForAll(0,static value=>true);", "SHP3015")]
    [InlineData("values.FindIndex(0,1,2,static value=>true);", "SHP3015")]
    [InlineData("values.FindIndex(count:1,match:static value=>true);", "SHP3015")]
    [InlineData("values.FindIndex(startIndex:0,startIndex:1,match:static value=>true);", "SHP3015")]
    [InlineData("values.FindIndex(match:static value=>true,0);", "SHP3015")]
    [InlineData("values.Exists(predicate:static value=>true);", "SHP3015")]
    [InlineData("values.FindIndex<int>(static value=>true);", "SHP3015")]
    [InlineData("Predicate<int> match=static value=>true;values.Exists(ref match);", "SHP3015")]
    [InlineData("values.FindIndex(true,static value=>true);", "SHP1004")]
    [InlineData("int start;values.FindIndex(start,static value=>true);", "SHP2001")]
    [InlineData("Predicate<int> match;values.Exists(match);", "SHP2001")]
    [InlineData("List<int> moved=values;values.Exists(static value=>true);", "OWN2001")]
    [InlineData("ref int first=ref values[0];values.Exists(static value=>true);first=3;", "OWN2002")]
    [InlineData("ReadOnlySpan<int> view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);values.Exists(static value=>true);int first=view[0];", "OWN2002")]
    [InlineData("values.FindIndex(Change(ref values),static value=>true);", "OWN2002")]
    [InlineData("values.FindIndex(0,Change(ref values),static value=>true);", "OWN2002")]
    [InlineData("values.Exists(Build(ref values));", "OWN2002")]
    [InlineData("values.Exists(Consume(values));", "OWN2002")]
    public void Invalid_shapes_uninitialized_values_and_source_invalidation_are_rejected(string body, string code)
    {
        var source = Source("List<int> values=new(){7};" + body + "return 0;",
            "static int Change(ref List<int> values){values.Clear();return 0;}static Predicate<int> Build(ref List<int> values){values.Clear();return static value=>true;}static Predicate<int> Consume(List<int> values)=>static value=>true;");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<Leaf> values=new();return values.Exists(static value=>true)?7:0;", "")]
    [InlineData("List<string> values=new();return values.FindIndex(static value=>true);", "")]
    [InlineData("return 0;", "static bool Bad<T>(in List<T> values,Predicate<T> match)=>values.Exists(match);")]
    public void Unproven_copy_elements_are_rejected(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
    }

    [Theory]
    [InlineData("Func<int,bool> match=static value=>true;return values.Exists(match)?7:0;")]
    [InlineData("return values.Exists(null)?7:0;")]
    [InlineData("int limit=7;return values.Exists(value=>value<limit)?7:0;")]
    public void Invalid_predicate_conversions_nulls_and_captures_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new();" + body));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(-1, 0)] [InlineData(4, 0)] [InlineData(0, -1)] [InlineData(2, 2)]
    [InlineData(1, int.MaxValue)] [InlineData(int.MaxValue, int.MaxValue)]
    public void Invalid_ranges_panic_before_any_predicate_call(int start, int count)
    {
        var source = Source($"List<int> values=new(){{0,0,0}};return values.FindIndex({start},{count},static value=>1/value>0);");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>((reference as TargetInvocationException)?.InnerException ?? reference);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("values.FindIndex(-1,Build())")]
    [InlineData("values.FindIndex(0,-1,Build())")]
    public void All_arguments_execute_before_range_validation(string call)
    {
        var source = Source("List<int> values=new();return " + call + ";", "static Predicate<int> Build(){int zero=0;int fail=1/zero;return static value=>true;}");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((reference as TargetInvocationException)?.InnerException ?? reference);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_queries_preserve_ranges_short_circuiting_and_copy_values(bool optimize)
    {
        var source = Source("""
            List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);
            if(values.FindIndex(17,10,static value=>value==23)!=23||values.FindIndex(24,static value=>value==23)!=-1)return 1;
            if(!values.Exists(static value=>value==32)||!values.TrueForAll(static value=>value<33)||values.Count!=33||values.Capacity!=40)return 2;
            List<int> danger=new(){7,0};if(danger.FindIndex(static value=>value==7||1/value>0)!=0||!danger.Exists(static value=>value==7||1/value>0)||danger.TrueForAll(static value=>value!=7&&1/value>0))return 3;
            List<Point> points=new(){new(){Value=7}};if(!points.Exists(static value=>{value.Value=99;return true;})||points[0].Value!=7)return 4;
            List<short> small=new(){1,7};if(Locate(in small,static value=>value==7)!=1)return 5;
            List<Empty> empty=new(7){new(),new()};if(empty.FindIndex(1,1,static value=>true)!=1||!empty.TrueForAll(static value=>true))return 6;
            List<bool> bits=new(){false,true};if(bits.FindIndex(static value=>value)!=1||bits.TrueForAll(static value=>value))return 8;
            List<int> none=new();return none.FindIndex(static value=>true)==-1&&!none.Exists(static value=>true)&&none.TrueForAll(static value=>false)?7:9;
            """, "static int Locate<T>(in List<T> values,Predicate<T> match)where T:unmanaged=>values.FindIndex(match);");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "queries.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
