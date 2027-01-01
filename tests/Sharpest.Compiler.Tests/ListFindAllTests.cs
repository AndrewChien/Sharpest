using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListFindAllTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Point{public int Value;}struct Empty{}enum E{A,B}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, int reallocations = 0, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations, reallocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""
                List<{{type}}> values=new(9){({{type}})1,({{type}})2,({{type}})3,({{type}})4};
                List<{{type}}> selected=values.FindAll(static value=>value%2==0);
                return selected.Count==2&&selected[0]==2&&selected[1]==4&&values.Count==4&&values.Capacity==9&&values[1]==2?7:0;
                """);
        yield return Case("bool", "List<bool> values=new(){true,false,true};var selected=values.FindAll(static value=>value);return selected.Count==2&&selected[0]&&selected[1]&&values.Count==3?7:0;");
        yield return Case("empty", "List<int> values=new();var selected=values.FindAll(static value=>1/value>0);return selected.Count==0&&selected.Capacity==0&&values.Count==0?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(7);var selected=values.FindAll(static value=>1/value>0);return selected.Count==0&&selected.Capacity==0&&values.Capacity==7?7:0;", 1);
        yield return Case("no_matches", "List<int> values=new(){1,3};var selected=values.FindAll(static value=>false);return selected.Count==0&&selected.Capacity==0&&values.Count==2?7:0;", 1);
        yield return Case("all_matches", "List<int> values=new(){1,2,3};var selected=values.FindAll(static value=>true);return selected.Count==3&&selected[0]==1&&selected[1]==2&&selected[2]==3?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(7){0};values.Clear();var selected=values.FindAll(static value=>1/value>0);return selected.Count==0&&values.Capacity==7?7:0;", 1);
        yield return Case("removed_prefix", "List<int> values=new(7){7,0};values.RemoveAt(1);var selected=values.FindAll(static value=>7/value>0);return selected.Count==1&&selected[0]==7?7:0;");
        yield return Case("growing_result", "List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);var selected=values.FindAll(static value=>value%2==0);if(selected.Count!=17||values.Count!=33||values.Capacity!=40)return 1;for(int i=0;i<17;i++)if(selected[i]!=i*2)return 2;return 7;", reallocations: 3);
        yield return Case("callback_once", "List<int> values=new(){1,2,3,4};var selected=values.FindAll(Check);return selected.Count==2&&selected[0]==2&&selected[1]==4?7:0;", 6, methods: "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("predicate_variable", "List<int> values=new(){1,7};Predicate<int> match=static value=>value==7;var selected=values.FindAll(match:match);return selected.Count==1&&selected[0]==7?7:0;");
        yield return Case("method_group", "List<int> values=new(){1,7};var selected=values.FindAll(Match);return selected.Count==1&&selected[0]==7?7:0;", methods: "static bool Match(int value)=>value==7;");
        yield return Case("readonly_generic", "List<short> values=new(){1,7};var selected=Select(in values,static value=>value==7);values.Clear();return selected.Count==1&&selected[0]==7&&values.Count==0?7:0;", methods: "static List<T> Select<T>(in List<T> values,Predicate<T> match)where T:unmanaged=>values.FindAll(match);");
        yield return Case("shared_alias", "List<int> values=new(){7};ref readonly List<int> alias=ref values;var selected=values.FindAll(static value=>true);return selected.Count==1&&selected[0]==7&&alias.Count==1?7:0;");
        yield return Case("independent_buffers", "List<int> values=new(){7,9};var selected=values.FindAll(static value=>true);values[0]=3;selected[1]=4;return values[0]==3&&values[1]==9&&selected[0]==7&&selected[1]==4?7:0;");
        yield return Case("replace_source", "List<int> values=new(){1,7};values=values.FindAll(static value=>value==7);return values.Count==1&&values[0]==7?7:0;");
        yield return Case("temporary_source", "var selected=Make().FindAll(static value=>value==7);return selected.Count==1&&selected[0]==7?7:0;", methods: "static List<int> Make()=>new(){1,7};");
        yield return Case("ignored_result", "List<int> values=new(){7};values.FindAll(static value=>true);values.Clear();return values.Count==0?7:0;");
        yield return Case("nested_result", "List<int> values=new(){1,2,3};var selected=values.FindAll(static value=>value>1).FindAll(static value=>value==3);return selected.Count==1&&selected[0]==3?7:0;", 3);
        yield return Case("factory_once", "List<int> values=new(){7};int trace=0;var selected=Once(ref values,ref trace).FindAll(Build(ref trace));return trace==12&&selected.Count==1&&selected[0]==7?7:0;", methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Predicate<int> Build(ref int trace){trace=trace*10+2;return static value=>true;}");
        yield return Case("empty_factory", "List<int> values=new();int calls=0;var selected=values.FindAll(Build(ref calls));return calls==1&&selected.Count==0?7:0;", 0, methods: "static Predicate<int> Build(ref int calls){calls++;return static value=>true;}");
        yield return Case("shared_factory", "List<int> values=new(){7};var selected=values.FindAll(Select(in values));return selected.Count==1&&selected[0]==7?7:0;", methods: "static Predicate<int> Select(in List<int> values)=>values.Count==1?Yes:No;static bool Yes(int value)=>true;static bool No(int value)=>false;");
        yield return Case("point_snapshots", "List<Point> values=new(){new(){Value=7}};var selected=values.FindAll(static value=>{value.Value=99;return true;});if(selected[0].Value!=7||values[0].Value!=7)return 1;selected[0]=new(){Value=3};return values[0].Value==7?7:0;");
        yield return Case("tuple", "List<(int id,bool active)> values=new(){(1,false),(7,true)};var selected=values.FindAll(static value=>value.active);return selected.Count==1&&selected[0].id==7?7:0;");
        yield return Case("nullable", "List<int?> values=new(){null,7,null};var selected=values.FindAll(static value=>!value.HasValue);return selected.Count==2&&!selected[0].HasValue&&!selected[1].HasValue?7:0;");
        yield return Case("enum", "List<E> values=new(){E.B,E.A,E.B};var selected=values.FindAll(static value=>value==E.B);return selected.Count==2&&selected[0]==E.B&&selected[1]==E.B?7:0;");
        yield return Case("zero_size", "List<Empty> values=new(7){new(),new()};var selected=values.FindAll(static value=>true);return selected.Count==2&&values.Count==2?7:0;", 0);
        yield return Case("no_default_required", "Predicate<int> yes=static value=>true;Predicate<int> no=static value=>false;List<Predicate<int>> values=new(){yes,no,yes};var selected=values.FindAll(static match=>match(7));return selected.Count==2&&selected[0](7)&&selected[1](7)?7:0;");
        yield return Case("user_method", "Other other=default;return other.FindAll(7);", 0, types: "struct Other{public readonly int FindAll(int value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Stable_independent_results_and_resources_match_fixed_csharp(string name, string source, int allocations, int reallocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(reallocations, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Sparse_results_grow_by_matches_instead_of_source_capacity()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);var selected=values.FindAll(static value=>value==32);return selected.Count==1&&selected.Capacity==4&&selected[0]==32&&values.Capacity==40?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(176, result.TotalAllocatedPayloadBytes);
        Assert.Equal(176, result.PeakLivePayloadBytes);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
    }

    [Theory]
    [InlineData("values.FindAll();", "SHP3015")]
    [InlineData("values.FindAll(0,static value=>true);", "SHP3015")]
    [InlineData("values.FindAll(predicate:static value=>true);", "SHP3015")]
    [InlineData("values.FindAll<int>(static value=>true);", "SHP3015")]
    [InlineData("Predicate<int> match=static value=>true;values.FindAll(ref match);", "SHP3015")]
    [InlineData("Predicate<int> match;values.FindAll(match);", "SHP2001")]
    [InlineData("List<int> moved=values;values.FindAll(static value=>true);", "OWN2001")]
    [InlineData("ref int first=ref values[0];values.FindAll(static value=>true);first=3;", "OWN2002")]
    [InlineData("values.FindAll(Build(ref values));", "OWN2002")]
    [InlineData("values.FindAll(Consume(values));", "OWN2002")]
    public void Invalid_calls_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;",
            "static Predicate<int> Build(ref List<int> values){values.Clear();return static value=>true;}static Predicate<int> Consume(List<int> values)=>static value=>true;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<Leaf> values=new();values.FindAll(static value=>true);return 0;", "")]
    [InlineData("List<string> values=new();values.FindAll(static value=>true);return 0;", "")]
    [InlineData("return 0;", "static List<T> Bad<T>(in List<T> values,Predicate<T> match)=>values.FindAll(match);")]
    public void Owning_or_unproven_copy_elements_are_rejected(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
    }

    [Theory]
    [InlineData("Func<int,bool> match=static value=>true;values.FindAll(match);")]
    [InlineData("values.FindAll(null);")]
    [InlineData("int limit=7;values.FindAll(value=>value<limit);")]
    public void Invalid_predicates_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new();" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("0,int.MinValue", "DivideByZeroException", "除数为零")]
    [InlineData("int.MinValue,0", "OverflowException", "溢出")]
    public void Predicate_panics_follow_original_element_order(string values, string exception, string message)
    {
        var source = Source("List<int> values=new(){" + values + "};var selected=values.FindAll(Check);return selected.Count;",
            "static bool Check(int value){if(value==0)return 1/value==0;return checked(-value)==0;}");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception, (reference is TargetInvocationException invocation ? invocation.InnerException : reference)!.GetType().Name);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains(message, Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_filter_preserves_order_growth_copy_values_and_independence(bool optimize)
    {
        var source = Source("""
            List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);
            var selected=values.FindAll(static value=>value%2==0);if(selected.Count!=17||values.Count!=33||values.Capacity!=40)return 1;
            for(int i=0;i<17;i++)if(selected[i]!=i*2)return 2;
            values.Clear();if(selected[16]!=32)return 3;
            List<Point> points=new(){new(){Value=7}};var copied=points.FindAll(static value=>{value.Value=99;return true;});
            if(copied[0].Value!=7||points[0].Value!=7)return 4;
            List<short> small=new(){1,7};var seven=Select(in small,static value=>value==7);small.Clear();if(seven.Count!=1||seven[0]!=7)return 5;
            List<Empty> zero=new(7){new(),new()};if(zero.FindAll(static value=>true).Count!=2)return 6;
            Predicate<int> yes=static value=>true;List<Predicate<int>> matches=new(){yes};if(!matches.FindAll(static match=>match(7))[0](7))return 8;
            List<int> none=new();var empty=none.FindAll(static value=>1/value>0);return empty.Count==0&&empty.Capacity==0?7:9;
            """, "static List<T> Select<T>(in List<T> values,Predicate<T> match)where T:unmanaged=>values.FindAll(match);");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "find-all.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
