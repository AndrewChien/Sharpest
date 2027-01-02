using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListGetRangeTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;using System.Runtime.InteropServices;class Leaf{public int Key;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("independent_prefix", "List<int> values=new(16){1,2,7,9};List<int> copy=values.GetRange(1,2);copy[0]=3;values.Clear();return copy.Count==2&&copy.Capacity==2&&copy[0]==3&&copy[1]==7&&values.Capacity==16?7:0;");
        yield return Case("full", "List<int> values=new(9){1,7};List<int> copy=values.GetRange(0,values.Count);values[1]=9;return copy.Capacity==2?copy[1]:0;");
        yield return Case("empty_source", "List<int> values=new();List<int> copy=values.GetRange(0,0);return copy.Count==0&&copy.Capacity==0?7:0;", 0);
        yield return Case("empty_tail", "List<int> values=new(9){7};List<int> copy=values.GetRange(values.Count,0);return copy.Count==0&&copy.Capacity==0&&values.Count==1?7:0;", 1);
        yield return Case("empty_middle", "List<int> values=new(9){1,7};List<int> copy=values.GetRange(1,0);copy.Add(7);return copy[0];");
        yield return Case("nullable", "List<bool?> values=new(){true,null,false};List<bool?> copy=values.GetRange(1,2);return copy[0] is null&&copy[1]==false?7:0;");
        yield return Case("floating", "List<double> values=new(){double.NaN,-0.0,7.5};List<double> copy=values.GetRange(0,3);return double.IsNaN(copy[0])&&BitConverter.DoubleToInt64Bits(copy[1])==long.MinValue&&copy[2]==7.5?7:0;");
        yield return Case("wide_struct", "List<Row> values=new(){new(){Key=1,A=11,B=13,C=17,D=19},new(){Key=7,A=23,B=29,C=31,D=37}};List<Row> copy=values.GetRange(1,1);Row changed=copy[0];changed.Key=9;copy[0]=changed;return values[1].Key==7&&copy[0].D==37?7:0;", types: "struct Row{public long Key,A,B,C,D;}");
        yield return Case("tuple", "List<(int Key,bool Active)> values=new(){(1,false),(7,true)};var copy=values.GetRange(1,1);return copy[0].Active?copy[0].Key:0;");
        yield return Case("enum", "List<Code> values=new(){Code.Low,Code.High};var copy=values.GetRange(1,1);return copy[0]==Code.High?7:0;", types: "enum Code:ulong{Low=0,High=0x8000000000000007UL}");
        yield return Case("nondefault_delegate", "List<Func<int>> values=new(){static()=>1,static()=>7};List<Func<int>> copy=values.GetRange(1,1);return copy[0]();");
        yield return Case("required_delegate_field", "List<Reader> values=new(){new(){Read=static()=>7}};var copy=values.GetRange(0,1);return copy[0].Read();", types: "struct Reader{public Func<int> Read;}");
        yield return Case("zero_size", "List<Unit> values=new(9){new(),new()};var copy=values.GetRange(1,1);return copy.Count==1&&copy.Capacity==1&&values.Count==2?7:0;", 0, types: "struct Unit{}");
        yield return Case("in_generic", "List<short> values=new(){1,7};List<short> copy=Part(in values);values.Clear();return copy[0];", methods: "static List<T> Part<T>(in List<T> values)where T:unmanaged=>values.GetRange(1,1);");
        yield return Case("readonly_and_shared", "List<int> values=new(){1,7};ref readonly List<int> read=ref values;var copy=read.GetRange(1,1);return read.Count==2&&values[1]==7?copy[0]:0;");
        yield return Case("field", "Shelf shelf=new(){Values=new(9){1,7},Other=new(){Key=1}};Leaf moved=shelf.Other;var copy=shelf.Values.GetRange(1,1);shelf.Values.Clear();return moved.Key==1?copy[0]:0;", 4, types: "class Shelf{public List<int> Values;public Leaf Other;}");
        yield return Case("temporary", "var copy=Make().GetRange(1,1);return copy[0];", methods: "static List<int> Make()=>new(9){1,7};");
        yield return Case("discarded_result", "List<int> values=new(){7};values.GetRange(0,1);return values[0];");
        yield return Case("returned_result", "List<int> values=new(){1,7};List<int> copy=Part(in values);values.Clear();return copy[0];", methods: "static List<int> Part(in List<int> values)=>values.GetRange(1,1);");
        yield return Case("source_assignment", "List<int> values=new(){1,7};values=values.GetRange(1,1);return values.Count==1&&values.Capacity==1?values[0]:0;");
        yield return Case("small_indices", "List<int> values=new(){1,7};sbyte index=1;ushort count=1;var copy=values.GetRange(index,count);return copy[0];");
        yield return Case("argument_snapshot", "List<int> values=new(){1,7,9};int offset=1;var copy=values.GetRange(offset,offset=2);return offset==2&&copy.Count==2?copy[0]:0;");
        yield return Case("named_count_snapshot", "List<int> values=new(){1,2,7};int n=2;var copy=values.GetRange(count:n,index:n=1);return n==1&&copy.Count==2?copy[1]:0;");
        yield return Case("once_and_textual_order", "List<int> values=new(){1,7};int trace=0;var copy=Once(ref values,ref trace).GetRange(count:Arg(ref trace,2,1),index:Arg(ref trace,3,1));return trace==123?copy[0]:0;", methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("last_borrow_use", "List<int> values=new(){1,7};ref int item=ref CollectionsMarshal.AsSpan(values)[0];int before=item;var copy=values.GetRange(1,1);values.Clear();return before==1?copy[0]:0;");
        yield return Case("user_method", "Other value=default;return value.GetRange(3,4);", 0, types: "struct Other{public int GetRange(int index,int count)=>index+count;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Ranges_match_fixed_csharp_with_exact_independent_storage(string name, string source, int allocations)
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
    [InlineData("values.GetRange();")]
    [InlineData("values.GetRange(0);")]
    [InlineData("values.GetRange(0,0,0);")]
    [InlineData("values.GetRange<int>(0,0);")]
    [InlineData("values.GetRange(start:0,count:0);")]
    [InlineData("values.GetRange(index:0,index:0);")]
    [InlineData("values.GetRange(count:0,0);")]
    [InlineData("int index=0;values.GetRange(ref index,0);")]
    public void Invalid_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new();" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3015");
    }

    [Theory]
    [InlineData("List<Leaf> values=new();values.GetRange(0,0);return 0;", "", "SHP3057")]
    [InlineData("List<string> values=new();values.GetRange(0,0);return 0;", "", "SHP3057")]
    [InlineData("return 0;", "static List<T> Bad<T>(in List<T> values)=>values.GetRange(0,0);", "SHP3057")]
    [InlineData("List<int> values;values.GetRange(0,0);return 0;", "", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;values.GetRange(0,0);return 0;", "", "OWN2001")]
    [InlineData("List<int> values=new(){7};ref int item=ref CollectionsMarshal.AsSpan(values)[0];var copy=values.GetRange(0,1);return item;", "", "OWN2002")]
    [InlineData("List<int> values=new(){7};var copy=values.GetRange(Change(ref values),0);return 0;", "static int Change(ref List<int> values){values.Clear();return 0;}", "OWN2002")]
    [InlineData("List<int> values=new(){7};var copy=values.GetRange(0,Consume(values));return 0;", "static int Consume(List<int> values)=>0;", "OWN2002")]
    [InlineData("List<int> values=new();values.GetRange(true,0);return 0;", "", "SHP1004")]
    public void Invalid_types_states_and_source_conflicts_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(-1,0)] [InlineData(0,-1)] [InlineData(3,0)] [InlineData(1,2)]
    [InlineData(int.MaxValue,0)] [InlineData(1,int.MaxValue)] [InlineData(int.MinValue,int.MinValue)]
    public void Invalid_ranges_cannot_read_reserved_capacity(int index, int count)
    {
        var source = Source($"List<int> values=new(9){{1,7}};var copy=values.GetRange({index},{count});return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Result_allocates_only_the_requested_payload_without_reallocation()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(128){1,2,7};var copy=values.GetRange(1,2);return copy[1];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.Equal(520, result.TotalAllocatedPayloadBytes);
        Assert.Equal(520, result.PeakLivePayloadBytes);
    }

    [Fact]
    public void Arguments_finish_before_range_validation()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};var copy=values.GetRange(-1,Divide(0));return 0;", "static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public async Task Native_ranges_use_bulk_copy_and_preserve_counts_and_values(bool optimize, bool invalid)
    {
        var source = Source(invalid ? "List<Unit> values=new(9){new()};var copy=values.GetRange(1,1);return 1;" : """
            List<int> values=new(48);for(int i=0;i<35;i++)values.Add(i);
            var copy=values.GetRange(count:33,index:1);values.Clear();if(copy.Count!=33||copy.Capacity!=33||values.Capacity!=48)return 1;
            for(int i=0;i<33;i++)if(copy[i]!=i+1)return 2;
            List<Reader> readers=new(){new(){Read=static()=>7}};var saved=readers.GetRange(0,1);readers.Clear();if(saved[0].Read()!=7)return 3;
            List<bool?> flags=new(){true,null,false};var tail=flags.GetRange(1,2);if(tail[0] is not null||tail[1].Value)return 4;
            List<Row> rows=new(){new(){Key=1,A=11,B=13,C=17,D=19},new(){Key=7,A=23,B=29,C=31,D=37}};
            var row=rows.GetRange(1,1);Row changed=row[0];changed.Key=9;row[0]=changed;if(rows[1].Key!=7||row[0].D!=37)return 5;
            List<Unit> units=new(int.MaxValue){new(),new()};var all=units.GetRange(0,2);if(all.Count!=2||all.Capacity!=2)return 6;
            var empty=units.GetRange(2,0);if(empty.Count!=0||empty.Capacity!=0)return 8;
            return 7;
            """, types: "struct Unit{}struct Reader{public Func<int> Read;}struct Row{public long Key,A,B,C,D;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (!invalid) Assert.Contains("call void @llvm.memcpy.p0.p0.i64", compilation.EmitLlvm());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "get-range.exe"), optimize);
        Assert.Equal(invalid ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
