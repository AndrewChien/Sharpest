using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListFindTests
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
                List<{{type}}> values=new(9){({{type}})1,({{type}})2,({{type}})3,({{type}})4};
                return values.Find(static value=>value%2==0)==2&&values.FindLast(static value=>value%2==0)==4&&
                    values.FindLastIndex(static value=>value%2==0)==3&&values.FindLastIndex(2,static value=>value%2==0)==1&&
                    values.FindLastIndex(2,1,static value=>value%2==0)==-1&&values.Count==4&&values.Capacity==9?7:0;
                """);
        yield return Case("bool", "List<bool> values=new(){true,false,true};return !values.Find(static value=>!value)&&values.FindLast(static value=>value)&&values.FindLastIndex(static value=>value)==2?7:0;");
        yield return Case("empty", "List<int> values=new();return values.Find(static value=>1/value>0)==0&&values.FindLast(static value=>1/value>0)==0&&values.FindLastIndex(static value=>1/value>0)==-1&&values.FindLastIndex(-1,static value=>1/value>0)==-1&&values.FindLastIndex(-1,0,static value=>1/value>0)==-1?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(7);return values.FindLastIndex(-1,0,static value=>1/value>0)==-1&&values.FindLast(static value=>true)==0&&values.Capacity==7?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(7){0};values.Clear();return values.FindLast(static value=>1/value>0)==0&&values.FindLastIndex(static value=>1/value>0)==-1?7:0;");
        yield return Case("removed_prefix", "List<int> values=new(7){7,0};values.RemoveAt(1);return values.FindLast(static value=>7/value>0)==7&&values.FindLastIndex(static value=>7/value>0)==0?7:0;");
        yield return Case("absolute_ranges", "List<int> values=new(){7,7,0,7};return values.FindLastIndex(3,2,static value=>value==7)==3&&values.FindLastIndex(2,2,static value=>value==7)==1&&values.FindLastIndex(2,1,static value=>value==7)==-1&&values.FindLastIndex(0,1,static value=>value==7)==0?7:0;");
        yield return Case("zero_ranges", "List<int> values=new(){0,0,0};return values.FindLastIndex(0,0,static value=>1/value>0)==-1&&values.FindLastIndex(2,0,static value=>1/value>0)==-1?7:0;");
        yield return Case("not_found", "List<int> values=new(){1,3};return values.Find(static value=>false)==0&&values.FindLast(static value=>false)==0&&values.FindLastIndex(static value=>false)==-1?7:0;");
        yield return Case("forward_short_circuit", "List<int> values=new(){7,0};return values.Find(static value=>value==7||1/value>0)==7?7:0;");
        yield return Case("reverse_short_circuit", "List<int> values=new(){0,7};return values.FindLast(static value=>value==7||1/value>0)==7&&values.FindLastIndex(static value=>value==7||1/value>0)==1?7:0;");
        yield return Case("forward_call_count", "List<int> values=new(){1,2,3,4};return values.Find(Check)==2?7:0;", 3, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("reverse_value_call_count", "List<int> values=new(){1,2,3,4};return values.FindLast(Check)==4?7:0;", 2, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("reverse_index_call_count", "List<int> values=new(){0,2,1,3};return values.FindLastIndex(Check)==1?7:0;", 4, "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("point_snapshot", "List<Point> values=new(){new(){Value=7}};Point found=values.Find(static value=>{value.Value=99;return true;});found.Value=3;return values[0].Value==7&&values.FindLast(static value=>{value.Value=99;return true;}).Value==7?7:0;");
        yield return Case("default_bypasses_constructor", "List<Seed> values=new(){new()};Seed missing=values.Find(static value=>false);return missing.Value==0&&values.FindLast(static value=>false).Value==0&&values[0].Value==99?7:0;", types: "struct Seed{public int Value;public Seed(){Value=99;}}");
        yield return Case("readonly_generic", "List<short> values=new(){1,7};ref readonly List<short> alias=ref values;return Read(in values,static value=>value==7)==7&&alias.FindLastIndex(static value=>value==7)==1?7:0;", methods: "static T Read<T>(in List<T> values,Predicate<T> match)where T:unmanaged=>values.FindLast(match);");
        yield return Case("shared_alias", "List<int> values=new(){7};ref readonly List<int> alias=ref values;int found=values.FindLast(static value=>true);return found==7&&alias.Count==1?7:0;");
        yield return Case("factory_once", "List<int> values=new(){7};int trace=0;return Once(ref values,ref trace).FindLast(Build(ref trace))==7&&trace==12?7:0;", methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Predicate<int> Build(ref int trace){trace=trace*10+2;return static value=>true;}");
        yield return Case("empty_factory", "List<int> values=new();int calls=0;return values.FindLast(Build(ref calls))==0&&calls==1?7:0;", 0, "static Predicate<int> Build(ref int calls){calls++;return static value=>true;}");
        yield return Case("shared_factory", "List<int> values=new(){7};return values.Find(Select(in values))==7?7:0;", methods: "static Predicate<int> Select(in List<int> values)=>values.Count==1?Yes:No;static bool Yes(int value)=>true;static bool No(int value)=>false;");
        yield return Case("output_argument_order", "List<int> values=new(){0,7};return values.FindLastIndex(match:Build(out var start),startIndex:start,count:1)==1?7:0;", methods: "static Predicate<int> Build(out int start){start=1;return static value=>value==7;}");
        foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
        {
            string[] arguments = ["startIndex:Mark(ref trace,1)", "count:Mark(ref trace,2)", "match:Build(ref trace)"];
            var trace = order.Aggregate(0, (value, next) => value * 10 + next + 1);
            yield return Case("named_" + trace, "List<int> values=new(){0,7,7,0};int trace=0;int index=values.FindLastIndex(" + string.Join(",", order.Select(position => arguments[position])) + $");return index==2&&trace=={trace}?7:0;", methods:
                "static int Mark(ref int trace,int token){trace=trace*10+token;return 2;}static Predicate<int> Build(ref int trace){trace=trace*10+3;return static value=>value==7;}");
        }
        yield return Case("tuple", "List<(int id,bool active)> values=new(){(1,true),(7,true)};return values.Find(static value=>value.active).id==1&&values.FindLast(static value=>value.active).id==7&&values.FindLast(static value=>false).id==0?7:0;");
        yield return Case("nullable", "List<int?> values=new(){null,7,null};return values.Find(static value=>value.HasValue).Value==7&&!values.FindLast(static value=>false).HasValue&&values.FindLastIndex(static value=>!value.HasValue)==2?7:0;");
        yield return Case("enum", "List<E> values=new(){E.B,E.A,E.B};return values.FindLast(static value=>value==E.B)==E.B&&values.FindLast(static value=>false)==E.A&&values.FindLastIndex(static value=>value==E.A)==1?7:0;");
        yield return Case("zero_size", "List<Empty> values=new(7){new(),new()};Empty found=values.Find(static value=>true);Empty missing=values.FindLast(static value=>false);return values.FindLastIndex(static value=>true)==1&&values.Count==2?7:0;", 0);
        yield return Case("delegate_index", "Predicate<int> yes=static value=>true;Predicate<int> no=static value=>false;List<Predicate<int>> values=new(){yes,no,yes};return values.FindLastIndex(static match=>match(7))==2?7:0;");
        yield return Case("temporary_and_after_move", "int found=Make().FindLast(static value=>true);List<int> values=new(){7};values.Find(static value=>true);List<int> moved=values;return found==7&&moved.Count==1?7:0;", 2, "static List<int> Make()=>new(){7};");
        yield return Case("user_methods", "Other value=default;return value.Find(7)==7&&value.FindLast(7)==7&&value.FindLastIndex(7)==7?7:0;", 0, types: "struct Other{public readonly int Find(int value)=>value;public readonly int FindLast(int value)=>value;public readonly int FindLastIndex(int value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Find_values_and_reverse_indices_match_fixed_csharp(string name, string source, int allocations)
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
    [InlineData("values.Find();", "SHP3015")]
    [InlineData("values.FindLast(0,static value=>true);", "SHP3015")]
    [InlineData("values.FindLastIndex(count:1,match:static value=>true);", "SHP3015")]
    [InlineData("values.FindLastIndex(match:static value=>true,0);", "SHP3015")]
    [InlineData("values.FindLastIndex(startIndex:0,startIndex:1,match:static value=>true);", "SHP3015")]
    [InlineData("values.FindLastIndex<int>(static value=>true);", "SHP3015")]
    [InlineData("Predicate<int> match=static value=>true;values.Find(ref match);", "SHP3015")]
    [InlineData("values.FindLastIndex(true,static value=>true);", "SHP1004")]
    [InlineData("Predicate<int> match;values.FindLast(match);", "SHP2001")]
    [InlineData("List<int> moved=values;values.Find(static value=>true);", "OWN2001")]
    [InlineData("ref int first=ref values[0];values.FindLast(static value=>true);first=3;", "OWN2002")]
    [InlineData("values.FindLastIndex(Change(ref values),static value=>true);", "OWN2002")]
    [InlineData("values.Find(Build(ref values));", "OWN2002")]
    [InlineData("values.FindLast(Build(ref values));", "OWN2002")]
    public void Invalid_calls_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;",
            "static int Change(ref List<int> values){values.Clear();return 0;}static Predicate<int> Build(ref List<int> values){values.Clear();return static value=>true;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory] [InlineData("Find")] [InlineData("FindLast")] [InlineData("FindLastIndex")]
    public void Owning_elements_are_not_implicitly_copied(string method)
    {
        var compilation = FrontendTests.Compile(Source($"List<Leaf> values=new();values.{method}(static value=>true);return 0;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
        Assert.False(compilation.Success);
    }

    [Theory]
    [InlineData("Find", "Predicate<int>")] [InlineData("FindLast", "Predicate<int>")]
    [InlineData("Find", "Handler")] [InlineData("FindLast", "Handler")]
    public void Value_queries_require_a_valid_default_even_when_a_match_is_possible(string method, string type)
    {
        var compilation = FrontendTests.Compile(Source($"List<{type}> values=new();values.{method}(static value=>true);return 0;", types: "struct Handler{public Predicate<int> Match;}"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3005");
        Assert.False(compilation.Success);
    }

    [Theory]
    [InlineData(0, 0, 0)] [InlineData(0, -2, 0)] [InlineData(0, -1, 1)]
    [InlineData(3, -1, 0)] [InlineData(3, 3, 0)] [InlineData(3, 0, -1)] [InlineData(3, 1, 3)]
    [InlineData(3, 2, 4)] [InlineData(3, int.MinValue, 0)] [InlineData(3, int.MaxValue, 0)]
    [InlineData(3, 1, int.MaxValue)] [InlineData(3, 1, int.MinValue)]
    public void Invalid_reverse_ranges_panic_before_the_predicate(int length, int start, int count)
    {
        var source = Source($"List<int> values=new();for(int i=0;i<{length};i++)values.Add(0);return values.FindLastIndex({start},{count},static value=>1/value>0);");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>((reference as TargetInvocationException)?.InnerException ?? reference);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("values.FindLastIndex(0,Build())")]
    [InlineData("values.FindLastIndex(-1,1,Build())")]
    public void All_arguments_execute_before_reverse_range_validation(string call)
    {
        var source = Source("List<int> values=new();return " + call + ";", "static Predicate<int> Build(){int zero=0;int fail=1/zero;return static value=>true;}");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((reference as TargetInvocationException)?.InnerException ?? reference);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_reverse_queries_preserve_copy_results_and_reject_invalid_ranges(bool optimize)
    {
        var source = Source("""
            List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);
            if(values.Find(static value=>value>20)!=21||values.FindLast(static value=>value<30)!=29)return 1;
            if(values.FindLastIndex(25,10,static value=>value%3==0)!=24||values.FindLastIndex(25,static value=>value==31)!=-1)return 2;
            if(values.FindLastIndex(0,0,static value=>1/value>0)!=-1||values.FindIndex(static value=>value==23)!=23)return 3;
            List<Point> points=new(){new(){Value=7}};Point found=points.FindLast(static value=>{value.Value=99;return true;});
            if(found.Value!=7||points[0].Value!=7||points.Find(static value=>false).Value!=0)return 4;
            List<Empty> zero=new(7){new(),new()};if(zero.FindLastIndex(static value=>true)!=1)return 5;
            List<int> none=new();if(none.FindLastIndex(-1,0,static value=>1/value>0)!=-1||none.FindLast(static value=>true)!=0)return 6;
            List<int> danger=new(){0,7};return danger.FindLast(static value=>value==7||1/value>0)==7?7:8;
            """);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        using var directory = new TestDirectory();
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "find.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
        foreach (var body in new[] { "List<int> values=new();return values.FindLastIndex(0,0,static value=>true);", "List<int> values=new(){0,0,0};return values.FindLastIndex(2,4,static value=>1/value>0);" })
        {
            var invalid = FrontendTests.Compile(Source(body));
            Assert.True(invalid.Success, string.Join("\n", invalid.Diagnostics));
            var failed = await NativeBuild.BuildAsync(invalid, Path.Combine(directory.Path, "invalid.exe"), optimize);
            Assert.Equal(70, (await ProcessRunner.RunAsync(failed.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
        }
    }
}
