using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListSearchTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Pair{public int Value;}" +
        types + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string body, int allocations = 1, string members = "", string types = "") =>
        [name, Source(body, members, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("first", "List<int> values=new(){7,3,7};return values.IndexOf(7)==0&&values.Contains(7)?7:0;");
        yield return Case("middle", "List<int> values=new(){1,7,3};return values.IndexOf(item:7)==1&&values.Contains(item:7)?7:0;");
        yield return Case("last", "List<int> values=new(){1,3,7};return values.IndexOf(7)==2?7:0;");
        yield return Case("missing", "List<int> values=new(){1,3,7};return values.IndexOf(0)==-1&&!values.Contains(0)?7:0;");
        yield return Case("empty", "List<int> values=new();return values.IndexOf(0)==-1&&!values.Contains(0)?7:0;", allocations: 0);
        yield return Case("reserved_empty", "List<int> values=new(17);return values.IndexOf(0)==-1&&!values.Contains(0)?7:0;");
        yield return Case("unused_capacity", "List<int> values=new(17){7};return values.IndexOf(0)==-1&&!values.Contains(0)&&values.Count==1&&values.Capacity==17?7:0;");
        yield return Case("clear", "List<int> values=new(17){7,3};values.Clear();return values.IndexOf(7)==-1&&!values.Contains(7)?7:0;");
        yield return Case("remove", "List<int> values=new(17){1,7};values.RemoveAt(1);return values.IndexOf(7)==-1&&!values.Contains(7)?7:0;");
        yield return Case("remove_range", "List<int> values=new(17){1,3,7};values.RemoveRange(1,2);return values.IndexOf(7)==-1&&!values.Contains(3)?7:0;");
        yield return Case("reuse", "List<int> values=new(17){7};values.Clear();values.Add(3);return values.IndexOf(3)==0&&!values.Contains(7)?7:0;");
        yield return Case("integer_edges", "List<int> values=new(){int.MinValue,0,int.MaxValue};return values.IndexOf(int.MaxValue)==2&&values.Contains(int.MinValue)?7:0;");
        yield return Case("byte", "List<byte> values=new(){0,128,255};return values.IndexOf(255)==2&&values.Contains(128)?7:0;");
        yield return Case("char", "List<char> values=new(){(char)0,(char)55296,(char)65535};return values.IndexOf((char)65535)==2&&values.Contains((char)55296)?7:0;");
        yield return Case("bool", "List<bool> values=new(){false,false,true};return values.IndexOf(true)==2&&values.Contains(false)?7:0;");
        yield return Case("bool_missing", "List<bool> values=new(){false,false};return values.IndexOf(true)==-1&&!values.Contains(true)?7:0;");
        yield return Case("promotion", "List<int> values=new(){7};byte item=7;return values.IndexOf(item)==0&&values.Contains(item)?7:0;");
        yield return Case("readonly", "List<int> values=new(){7};return Read(in values)&&values.Count==1?7:0;", members:
            "static bool Read(in List<int> values)=>values.Contains(7)&&values.IndexOf(7)==0;");
        yield return Case("ref_readonly", "List<int> values=new(){7};ref readonly List<int> alias=ref values;return alias.Contains(7)&&alias.IndexOf(7)==0?7:0;");
        yield return Case("ref", "List<int> values=new(){7};return Read(ref values)&&values.Contains(7)?7:0;", members:
            "static bool Read(ref List<int> values)=>values.IndexOf(7)==0;");
        yield return Case("move_after", "List<int> values=new(){7};bool found=values.Contains(7);List<int> moved=values;return found&&moved.IndexOf(7)==0?7:0;");
        yield return Case("mutation_after", "List<int> values=new(){7};bool found=values.Contains(7);values.Clear();return found&&values.IndexOf(7)==-1?7:0;");
        yield return Case("ignored", "List<int> values=new(){7};values.Contains(7);values.IndexOf(7);return values.Count==1?7:0;");
        yield return Case("receiver_and_item_once", "List<int> values=new(){7};int trace=0;return Once(ref values,ref trace).Contains(Next(ref trace))&&trace==12?7:0;", members:
            "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int Next(ref int trace){trace=trace*10+2;return 7;}");
        yield return Case("temporary", "int trace=0;return Make(ref trace).IndexOf(Next(ref trace))==0&&trace==12?7:0;", members:
            "static List<int> Make(ref int trace){trace=trace*10+1;return new(){7};}static int Next(ref int trace){trace=trace*10+2;return 7;}");
        yield return Case("struct_field", "Holder value=new(){Values=new(){7}};return value.Values.Contains(7)&&value.Values.IndexOf(7)==0?7:0;", types:
            "struct Holder{public List<int> Values;}");
        yield return Case("class_field", "Holder value=new(){Values=new(){7}};return value.Values.Contains(7)&&value.Values.IndexOf(7)==0?7:0;", allocations: 2, types:
            "class Holder{public List<int> Values;}");
        yield return Case("generic_owner", "Query<bool> query=default;List<int> values=new(){7};return query.Read(in values)?7:0;", types:
            "struct Query<T>{public readonly bool Read(in List<int> values)=>values.Contains(7)&&values.IndexOf(7)==0;}");
        yield return Case("local_function", "List<int> values=new(){7};bool Has(in List<int> items)=>items.Contains(7);return Has(in values)?7:0;");
        yield return Case("user_conversion", "List<int> values=new(){7};return values.Contains(new Needle{Value=7})&&values.IndexOf(new Needle{Value=7})==0?7:0;", types:
            "struct Needle{public int Value;public static implicit operator int(Needle item)=>item.Value;}");
        yield return Case("user_methods", "Other value=default;return value.Contains(7)&&value.IndexOf(7)==7?7:0;", allocations: 0, types:
            "struct Other{public readonly bool Contains(int item)=>item==7;public readonly int IndexOf(int item)=>item;}");
        yield return Case("unrelated_extension", "int[] values=[7];return values.Contains(7)?7:0;", types:
            "static class Extensions{public static bool Contains(this int[] values,int item)=>values[0]==item;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Scalar_search_matches_csharp_without_search_allocations(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(name, source, allocations);
    }

    [Theory]
    [InlineData("int", "-1", "7")]
    [InlineData("byte", "0", "255")]
    [InlineData("char", "'x'", "(char)65535")]
    [InlineData("bool", "false", "true")]
    public void All_prefix_lengths_and_match_positions_cover_vector_and_tail_boundaries(string type, string fill, string item)
    {
        var source = Source($$"""
            for(int count=0;count<=33;count++){
                List<{{type}}> values=new(count+3);
                for(int index=0;index<count;index++)values.Add({{fill}});
                if(values.IndexOf({{item}})!=-1||values.Contains({{item}}))return 1;
                for(int index=0;index<count;index++){
                    values[index]={{item}};
                    if(values.IndexOf({{item}})!=index||!values.Contains({{item}}))return 2;
                    values[index]={{fill}};
                }
            }
            return 7;
            """);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(type, source, 34);
    }

    private static void Check(string name, string source, int allocations)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("List<int> values=new();return values.IndexOf();", "SHP3015")]
    [InlineData("List<int> values=new();return values.Contains(1,2)?7:0;", "SHP3015")]
    [InlineData("List<int> values=new();return values.IndexOf(1,0,0,0);", "SHP3015")]
    [InlineData("List<int> values=new();return values.IndexOf(value:1);", "SHP3015")]
    [InlineData("List<int> values=new();return values.Contains(value:1)?7:0;", "SHP3015")]
    [InlineData("List<int> values=new();int item=7;return values.IndexOf(in item);", "SHP3015")]
    [InlineData("List<int> values=new();int item=7;return values.Contains(ref item)?7:0;", "SHP3015")]
    [InlineData("List<int> values=new();return values.IndexOf<int>(7);", "SHP3015")]
    [InlineData("List<int> values=new();return values.Contains<int>(7)?7:0;", "SHP3015")]
    [InlineData("List<Leaf> values=new();return values.IndexOf(new Leaf());", "SHP3015")]
    [InlineData("List<Pair> values=new();return values.Contains(default)?7:0;", "SHP3015")]
    [InlineData("List<int?> values=new();return values.IndexOf(null);", "SHP3015")]
    [InlineData("List<int> values=new();return values.IndexOf(true);", "SHP1004")]
    [InlineData("List<byte> values=new();return values.Contains(256)?7:0;", "SHP1004")]
    [InlineData("List<int> values;return values.IndexOf(7);", "SHP2001")]
    [InlineData("List<int> values=new();int item;return values.Contains(item)?7:0;", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;return values.IndexOf(7);", "OWN2001")]
    [InlineData("List<int> values=new(){7};return values.IndexOf(Change(ref values));", "OWN2002")]
    [InlineData("List<int> values=new(){7};return values.Contains(Change(ref values))?7:0;", "OWN2002")]
    [InlineData("List<int> values=new(){7};return values.IndexOf(Consume(values));", "OWN2002")]
    [InlineData("List<int> values=new(){7};ref int item=ref values[0];int index=values.IndexOf(7);item=3;return index;", "OWN2002")]
    public void Invalid_shapes_and_live_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "static int Change(ref List<int> values){values.Add(7);return 7;}static int Consume(List<int> values)=>values.Count;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Contains_lowers_to_one_readonly_search_and_an_integer_comparison()
    {
        var source = Source("List<int> values=new(1){7};int calls=0;return values.Contains(Next(ref calls))&&calls==1?7:0;",
            "static int Next(ref int calls){calls++;return 7;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var instructions = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Main").Blocks.SelectMany(block => block.Instructions).ToArray();
        var search = Assert.Single(instructions.OfType<LirIndexOfAny>());
        Assert.Equal(search.First, search.Second);
        Assert.IsType<SpanTypeSymbol>(search.Source.Type);
        Assert.True(((SpanTypeSymbol)search.Source.Type).ReadOnly);
        Assert.Single(instructions.OfType<LirCall>(), call => call.Function.Name == "Next");
        Assert.Single(instructions.OfType<LirBinary>(), binary => binary.Operator == BinaryOperator.GreaterOrEqual && binary.Left.Slot == search.Target && binary.Right == Operand.Int(0));
    }
}
