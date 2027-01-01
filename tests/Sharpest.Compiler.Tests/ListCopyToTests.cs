using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListCopyToTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;struct Point{public int Value;}struct Empty{}class Leaf{public int Value;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""List<{{type}}> values=new(8){({{type}})1,({{type}})2,({{type}})7};{{type}}[] target=new {{type}}[3];values.CopyTo(target);return target[0]==1&&target[1]==2&&target[2]==7&&values.Count==3&&values.Capacity==8?7:0;""");
        yield return Case("bool", "List<bool> values=new(){true,false};bool[] target={false,true,true};values.CopyTo(target);return target[0]&&!target[1]&&target[2]?7:0;");
        yield return Case("offset", "List<int> values=new(8){1,7};int[] target={9,9,9,9};values.CopyTo(array:target,arrayIndex:1);return target[0]==9&&target[1]==1&&target[2]==7&&target[3]==9&&values.Capacity==8?7:0;");
        yield return Case("range", "List<int> values=new(8){1,2,7,9};int[] target={11,11,11,11,11};values.CopyTo(1,target,1,2);return target[0]==11&&target[1]==2&&target[2]==7&&target[3]==11&&target[4]==11&&values[1]==2?7:0;");
        yield return Case("named_range", "List<int> values=new(){1,2,7,9};int[] target=new int[2];values.CopyTo(count:2,arrayIndex:0,array:target,index:1);return target[0]==2&&target[1]==7?7:0;");
        yield return Case("empty", "List<int> values=new();int[] target=new int[0];values.CopyTo(target);values.CopyTo(target,0);values.CopyTo(0,target,0,0);return values.Count==0&&target.Length==0?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(8);int[] target=new int[0];values.CopyTo(target);return values.Count==0&&values.Capacity==8?7:0;", 1);
        yield return Case("cleared_prefix", "List<int> values=new(8){7};values.Clear();int[] target=new int[0];values.CopyTo(target);return values.Count==0?7:0;", 1);
        yield return Case("removed_prefix", "List<int> values=new(8){1,7,9};values.RemoveAt(2);int[] target=new int[2];values.CopyTo(target);return target[0]==1&&target[1]==7?7:0;");
        yield return Case("zero_range_at_end", "List<int> values=new(8){7};int[] target={9};values.CopyTo(values.Count,target,target.Length,0);return target[0]==9&&values[0]==7?7:0;");
        yield return Case("independent_copy", "List<Point> values=new(){new(){Value=1},new(){Value=7}};Point[] target=new Point[2];values.CopyTo(target);target[0].Value=3;values[1]=new(){Value=9};return values[0].Value==1&&target[0].Value==3&&target[1].Value==7?7:0;");
        yield return Case("nullable", "List<int?> values=new(){null,7};int?[] target={1,2,3};values.CopyTo(target,1);return target[0].Value==1&&!target[1].HasValue&&target[2].Value==7?7:0;");
        yield return Case("tuple", "List<(int id,bool active)> values=new(){(1,false),(7,true)};(int id,bool active)[] target=new (int id,bool active)[2];values.CopyTo(target);return target[0].id==1&&target[1].id==7&&target[1].active?7:0;");
        yield return Case("delegate", "Func<int> one=static()=>1;Func<int> seven=static()=>7;List<Func<int>> values=new(){one,seven};Func<int>[] target={one,one,one};values.CopyTo(target,1);return target[0]()==1&&target[1]()==1&&target[2]()==7?7:0;");
        yield return Case("zero_size", "List<Empty> values=new(8){new(),new(),new()};Empty[] target=new Empty[5];values.CopyTo(target,1);values.CopyTo(3,target,5,0);return values.Count==3&&values.Capacity==8&&target.Length==5?7:0;", 0);
        yield return Case("readonly_source", "List<int> values=new(){1,7};int[] target=new int[2];ref readonly List<int> alias=ref values;alias.CopyTo(target);return target[1];");
        yield return Case("generic", "List<short> values=new(){1,7};short[] target=new short[2];Transfer(in values,ref target);values.Clear();return target[1];", methods: "static void Transfer<T>(in List<T> values,ref T[] target)where T:unmanaged{values.CopyTo(target);}");
        yield return Case("source_and_target_field", "Shelf shelf=new(){Values=new(8){1,7},Target=new int[3]};shelf.Values.CopyTo(shelf.Target,1);return shelf.Target[1]==1&&shelf.Target[2]==7?shelf.Values[1]:0;", 3, types: "class Shelf{public List<int> Values;public int[] Target;}");
        yield return Case("temporary_source", "int[] target=new int[2];Make().CopyTo(target);return target[1];", methods: "static List<int> Make()=>new(){1,7};");
        yield return Case("temporary_target", "List<int> values=new(){1,7};values.CopyTo(new int[2]);return values[1];");
        yield return Case("target_expression", "List<int> values=new(){1,7};int[] target=new int[3];int calls=0;values.CopyTo(Get(ref target,ref calls),1);return calls==1&&target[2]==7?7:0;", methods: "static ref int[] Get(ref int[] target,ref int calls){calls++;return ref target;}");
        yield return Case("shared_queries", "List<int> values=new(){1,7};int[] target=new int[3];values.CopyTo(index:0,array:target,arrayIndex:Tail(in target),count:Size(in values));return target[1]==1&&target[2]==7?7:0;", methods: "static int Tail(in int[] target)=>target.Length-2;static int Size(in List<int> values)=>values.Count;");
        yield return Case("argument_snapshot", "List<int> values=new(){1,7,9};int[] target=new int[4];int offset=1;values.CopyTo(index:offset,array:target,arrayIndex:offset=2,count:1);return offset==2&&target[2]==7&&target[1]==0?7:0;");
        yield return Case("named_count_snapshot", "List<int> values=new(){1,2,7};int[] target=new int[2];int count=2;values.CopyTo(count:count,array:target,index:count=1,arrayIndex:0);return count==1&&target[0]==2&&target[1]==7?7:0;");
        const string trace = "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static ref int[] Target(ref int[] target,ref int trace){trace=trace*10+2;return ref target;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("receiver_and_named_arguments_once", "List<int> values=new(){1,2,7};int[] target=new int[4];int trace=0;Once(ref values,ref trace).CopyTo(array:Target(ref target,ref trace),index:Arg(ref trace,3,1),arrayIndex:Arg(ref trace,4,1),count:Arg(ref trace,5,2));return trace==12345&&target[0]==0&&target[1]==2&&target[2]==7&&target[3]==0?7:0;", methods: trace);
        yield return Case("small_indices", "List<int> values=new(){1,7};int[] target=new int[2];sbyte index=1;byte arrayIndex=0;ushort count=1;values.CopyTo(index,target,arrayIndex,count);return target[0];");
        yield return Case("last_target_borrow_use", "List<int> values=new(){1,7};int[] target={9,9};ref readonly int first=ref target[0];int before=first;values.CopyTo(target);return before==9&&target[1]==7?7:0;");
        yield return Case("source_and_target_remain_owned", "List<int> values=new(){1,7};int[] target=new int[2];values.CopyTo(target);values.Add(9);int[] moved=target;return moved[1]==7&&values.Count==3?7:0;");
        yield return Case("user_method", "Other other=default;return other.CopyTo(7);", 0, types: "struct Other{public int CopyTo(int value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Copy_matches_fixed_csharp_without_allocating_transfer_storage(string name, string source, int allocations)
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
    [InlineData("values.CopyTo();")]
    [InlineData("values.CopyTo(0,target,0);")]
    [InlineData("values.CopyTo<int>(target);")]
    [InlineData("values.CopyTo(destination:target);")]
    [InlineData("values.CopyTo(array:target,array:target);")]
    [InlineData("values.CopyTo(arrayIndex:0,target);")]
    [InlineData("values.CopyTo(ref target);")]
    [InlineData("int i=0;values.CopyTo(target,ref i);")]
    public void Invalid_call_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};int[] target=new int[2];" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3015");
    }

    [Theory]
    [InlineData("values.CopyTo(new byte[2]);")]
    [InlineData("values.CopyTo(new List<int>());")]
    [InlineData("Span<int> view=target;values.CopyTo(view);")]
    [InlineData("values.CopyTo(null);")]
    [InlineData("values.CopyTo(default);")]
    [InlineData("values.CopyTo(target,true);")]
    public void Wrong_targets_and_indices_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};int[] target=new int[2];" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<Leaf> values=new();Leaf[] target=new Leaf[0];values.CopyTo(target);return 0;", "")]
    [InlineData("return 0;", "static void Bad<T>(in List<T> values,ref T[] target){values.CopyTo(target);}")]
    public void Owning_or_unproven_copy_elements_are_rejected(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
    }

    [Theory]
    [InlineData("List<int> values;int[] target=new int[2];values.CopyTo(target);", "", "SHP2001")]
    [InlineData("List<int> values=new();int[] target;values.CopyTo(target);", "", "SHP2001")]
    [InlineData("List<int> values=new(){7};List<int> moved=values;int[] target=new int[2];values.CopyTo(target);", "", "OWN2001")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];int[] moved=target;values.CopyTo(target);", "", "OWN2001")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];ref readonly int[] alias=ref target;values.CopyTo(alias);", "", "SHP3006")]
    [InlineData("", "static void Bad(in List<int> values,in int[] target){values.CopyTo(target);}", "SHP3006")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];ref int first=ref values[0];values.CopyTo(target);first=1;", "", "OWN2002")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];ref int first=ref target[0];values.CopyTo(target);first=1;", "", "OWN2002")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];ReadOnlySpan<int> view=target;values.CopyTo(target);int read=view[0];", "", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.CopyTo(Build(ref values));", "static int[] Build(ref List<int> values){values.Clear();return new int[2];}", "OWN2002")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];values.CopyTo(target,Change(ref target));", "static int Change(ref int[] target){target=new int[2];return 0;}", "OWN2002")]
    [InlineData("List<int> values=new(){7};int[] target=new int[2];values.CopyTo(0,target,0,Consume(target));", "static int Consume(int[] target)=>1;", "OWN2002")]
    public void Invalid_lifetimes_and_conflicting_borrows_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(-1,0,0,3)] [InlineData(4,0,0,3)] [InlineData(2,0,2,3)]
    [InlineData(0,-1,1,3)] [InlineData(0,4,0,3)] [InlineData(0,2,2,3)]
    [InlineData(0,0,-1,3)] [InlineData(0,0,int.MaxValue,3)]
    [InlineData(int.MaxValue,0,0,3)] [InlineData(0,int.MaxValue,0,3)]
    [InlineData(0,0,1,0)]
    public void Invalid_ranges_are_rejected_before_copying(int index, int arrayIndex, int count, int size)
    {
        var source = Source($"List<int> values=new(8);for(int i=0;i<{size};i++)values.Add(i);int[] target=new int[3];values.CopyTo({index},target,{arrayIndex},{count});return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData("values.CopyTo(-1,target,0,Divide(0));")] [InlineData("values.CopyTo(0,target,-1,Divide(0));")]
    public void All_arguments_execute_before_validation(string body)
    {
        var source = Source("List<int> values=new(){7};int[] target=new int[2];" + body + "return 0;", "static int Divide(int value)=>1/value;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public async Task Native_copy_preserves_sentinels_and_checks_both_ranges(int scenario)
    {
        var body = scenario switch
        {
            1 => "List<int> values=new(8){7};int[] target=new int[3];values.CopyTo(1,target,0,int.MaxValue);return 1;",
            2 => "List<Empty> values=new(8){new(),new(),new()};Empty[] target=new Empty[2];values.CopyTo(target);return 1;",
            _ => """
                List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);
                int[] target=new int[37];for(int i=0;i<target.Length;i++)target[i]=-1;
                values.CopyTo(target,2);if(target[0]!=-1||target[1]!=-1||target[35]!=-1||target[36]!=-1)return 1;
                for(int i=0;i<33;i++)if(target[i+2]!=i)return 2;
                Transfer(in values,ref target);if(target[32]!=32||values.Count!=33||values.Capacity!=40)return 3;
                values.CopyTo(count:7,array:target,index:9,arrayIndex:1);for(int i=0;i<7;i++)if(target[i+1]!=i+9)return 4;
                List<Point> points=new(){new(){Value=7}};Point[] copied=new Point[1];points.CopyTo(copied);copied[0].Value=9;if(points[0].Value!=7)return 5;
                List<Empty> zero=new(8){new(),new()};Empty[] zeros=new Empty[3];zero.CopyTo(zeros,1);
                List<int> empty=new();int[] none=new int[0];empty.CopyTo(none);values.Clear();return target[1]==9?7:6;
                """
        };
        var source = Source(body, "static void Transfer<T>(in List<T> values,ref T[] target)where T:unmanaged{values.CopyTo(target);}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (scenario == 0) Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "copy-to.exe"), optimize: true);
        Assert.Equal(scenario == 0 ? 7 : 70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
