using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListRemoveTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Pair{public int Value;}enum E{Zero}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    private static IEnumerable<(string Type, string Fill, string Item)> Elements() =>
        [("int", "int.MinValue", "int.MaxValue"), ("sbyte", "sbyte.MinValue", "sbyte.MaxValue"),
         ("byte", "(byte)0", "byte.MaxValue"), ("short", "short.MinValue", "short.MaxValue"),
         ("ushort", "(ushort)0", "ushort.MaxValue"), ("char", "'\\0'", "(char)55296"), ("bool", "false", "true")];

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, fill, item) in Elements())
            yield return Case(type, $$"""
                List<{{type}}> values=new(5){ {{fill}}, {{item}}, {{item}}, {{fill}} };
                if(!values.Remove(item:{{item}})||values.Count!=3||values[0]!={{fill}}||values[1]!={{item}}||values[2]!={{fill}})return 1;
                if(!values.Remove({{item}})||values.Count!=2||values[0]!={{fill}}||values[1]!={{fill}})return 2;
                if(values.Remove({{item}})||values.Count!=2)return 3;
                if(!values.Remove({{fill}})||!values.Remove({{fill}})||values.Count!=0||values.Remove({{fill}}))return 4;
                return values.Capacity==5?7:0;
                """);
        yield return Case("empty_argument", "List<int> values=new();int calls=0;bool found=values.Remove(Next(ref calls));return !found&&calls==1&&values.Capacity==0?7:0;", 0,
            "static int Next(ref int calls){calls++;return 7;}");
        yield return Case("reserved_empty", "List<int> values=new(17);return !values.Remove(0)&&values.Count==0&&values.Capacity==17?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(17){7};values.Clear();if(values.Remove(7))return 1;values.Add(3);return !values.Remove(7)&&values.Count==1&&values[0]==3?7:0;");
        yield return Case("removed_prefix", "List<int> values=new(17){3,7};values.RemoveAt(1);return !values.Remove(7)&&values.Count==1&&values[0]==3?7:0;");
        yield return Case("element_argument", "List<int> values=new(){7,3,7};return values.Remove(values[0])&&values.Count==2&&values[0]==3&&values[1]==7?7:0;");
        yield return Case("shared_argument", "List<int> values=new(){7};return values.Remove(Read(in values))&&values.Count==0?7:0;", methods:
            "static int Read(in List<int> values)=>values[0];");
        yield return Case("snapshot", "List<int> values=new(){7,8};int item=7;return values.Remove(item++)&&item==8&&values[0]==8?7:0;");
        yield return Case("receiver_and_argument_once", "List<int> values=new(){7};int trace=0;return Once(ref values,ref trace).Remove(Next(ref trace))&&trace==12&&values.Count==0?7:0;", methods:
            "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int Next(ref int trace){trace=trace*10+2;return 7;}");
        yield return Case("temporary", "return Make().Remove(7)?7:0;", methods: "static List<int> Make()=>new(){7};");
        yield return Case("move_after", "List<int> values=new(){7,3};bool found=values.Remove(7);List<int> moved=values;return found&&moved[0]==3?7:0;");
        yield return Case("last_borrow_use", "List<int> values=new(){7,3};var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);ref int first=ref view[0];int item=first;return values.Remove(item)&&values[0]==3?7:0;");
        yield return Case("short_circuit", "List<int> values=new(){3};bool take=false;if(take&&values.Remove(3))return 1;return values.Count==1&&!values.Remove(7)&&values.Remove(3)?7:0;");
        yield return Case("ignored", "List<int> values=new(){7};values.Remove(7);values.Remove(7);return values.Count==0?7:0;");
        yield return Case("class_field", "Holder holder=new(){Values=new(){7}};return holder.Values.Remove(7)&&holder.Values.Count==0?7:0;", 2, types:
            "class Holder{public List<int> Values;}");
        yield return Case("struct_field", "Holder holder=new(){Values=new(){7}};return holder.Values.Remove(7)&&holder.Values.Count==0?7:0;", types:
            "struct Holder{public List<int> Values;}");
        yield return Case("conditional_receiver", "List<int> a=new(){7};List<int> b=new(){3};bool take=true;return (take?ref a:ref b).Remove(7)&&a.Count==0&&b.Count==1?7:0;", 2);
        yield return Case("conditional_receiver_false", "List<int> a=new(){3};List<int> b=new(){7};bool take=false;return (take?ref a:ref b).Remove(7)&&a.Count==1&&b.Count==0?7:0;", 2);
        yield return Case("ref_parameter", "List<int> values=new(){7};return Remove(ref values)&&values.Count==0?7:0;", methods:
            "static bool Remove(ref List<int> values)=>values.Remove(7);");
        yield return Case("generic_owner", "Query<bool> query=default;List<int> values=new(){7};return query.Remove(ref values)&&values.Count==0?7:0;", types:
            "struct Query<T>{public readonly bool Remove(ref List<int> values)=>values.Remove(7);}");
        yield return Case("user_conversion", "List<int> values=new(){7};return values.Remove(new Needle{Value=7})&&values.Count==0?7:0;", types:
            "struct Needle{public int Value;public static implicit operator int(Needle item)=>item.Value;}");
        yield return Case("user_method", "Other value=default;return value.Remove(7)?7:0;", 0, types:
            "struct Other{public readonly bool Remove(int item)=>item==7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Removal_matches_fixed_csharp_preserving_order_capacity_and_resources(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(name, source, allocations);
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
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<int> values=new();values.Remove();return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.Remove(1,2);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.Remove(value:7);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();int item=7;values.Remove(ref item);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();int item=7;values.Remove(in item);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.Remove<int>(7);return 0;", "SHP3015")]
    [InlineData("List<Leaf> values=new();values.Remove(new Leaf());return 0;", "SHP3015")]
    [InlineData("List<Pair> values=new();values.Remove(default);return 0;", "SHP3015")]
    [InlineData("List<E> values=new();values.Remove(E.Zero);return 0;", "SHP3015")]
    [InlineData("List<int?> values=new();values.Remove(null);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.Remove(true);return 0;", "SHP1004")]
    [InlineData("List<byte> values=new();values.Remove(256);return 0;", "SHP1004")]
    [InlineData("List<int> values;values.Remove(7);return 0;", "SHP2001")]
    [InlineData("List<int> values=new();int item;values.Remove(item);return 0;", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;values.Remove(7);return 0;", "OWN2001")]
    [InlineData("List<int> values=new();ref readonly List<int> alias=ref values;alias.Remove(7);return 0;", "SHP3006")]
    [InlineData("List<int> values=new(){7};ref int item=ref values[0];values.Remove(7);return item;", "OWN2002")]
    [InlineData("List<int> values=new(){7};ref readonly int item=ref values[0];values.Remove(7);return item;", "OWN2002")]
    [InlineData("List<int> values=new(){7};ref readonly int item=ref values[0];values.Remove(8);return item;", "OWN2002")]
    [InlineData("List<int> values=new(){7};var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);values.Remove(7);return view[0];", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.Remove(Change(ref values));return 0;", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.Remove(Consume(values));return 0;", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.Remove(values.Remove(7)?7:0);return 0;", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.Remove(out int item);return 0;", "SHP3015")]
    public void Invalid_calls_readonly_receivers_and_conflicting_borrows_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "static int Change(ref List<int> values){values.Clear();return 7;}static int Consume(List<int> values)=>values.Count;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Readonly_parameter_cannot_remove_even_from_an_empty_list()
    {
        var compilation = FrontendTests.Compile(Source("return 0;", "static bool Remove(in List<int> values)=>values.Remove(7);"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3006");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_removal_handles_all_scalar_widths_vector_tails_and_missing_values(bool optimize)
    {
        var body = "";
        foreach (var (type, fill, item) in Elements())
            body += $$"""
                {for(int hit=0;hit<2;hit++){List<{{type}}> values=new(35);for(int i=0;i<33;i++)values.Add({{fill}});values[hit==0?17:32]={{item}};
                if(!values.Remove({{item}})||values.Count!=32||values.Remove({{item}})||values.Capacity!=35)return 1;
                for(int i=0;i<values.Count;i++)if(values[i]!={{fill}})return 2;} }
                """;
        var source = Source(body + "return 7;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check("native_scalars", source, 14);
        var compilation = FrontendTests.Compile(source);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "remove.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
