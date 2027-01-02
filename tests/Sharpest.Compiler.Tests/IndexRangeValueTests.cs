using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IndexRangeValueTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 0, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("index_construction", "Index a=new(2),b=new(value:3,fromEnd:true),c=^4;return a.Value==2&&!a.IsFromEnd&&b.Value==3&&b.IsFromEnd&&c.Value==4&&c.IsFromEnd?7:0;");
        yield return Case("index_factories", "return Index.Start.Value==0&&!Index.Start.IsFromEnd&&Index.End.Value==0&&Index.End.IsFromEnd&&Index.FromStart(2).GetOffset(9)==2&&Index.FromEnd(2).GetOffset(9)==7?7:0;");
        yield return Case("index_implicit", "byte value=2;Index a=value,b='x',c=default;return a.Value==2&&b.Value==120&&c.Value==0&&!c.IsFromEnd?7:0;");
        yield return Case("index_offset_unchecked", "Index end=^int.MaxValue;return end.GetOffset(int.MinValue)==1&&end.GetOffset(0)==-int.MaxValue&&Index.End.GetOffset(int.MaxValue)==int.MaxValue&&Index.Start.GetOffset(-1)==0?7:0;");
        yield return Case("index_array_read_write", "int[] data=[1,3,7];Index last=^1,first=0;data[first]=7;return data[last]==7&&data[first]==7?7:0;", 1);
        yield return Case("index_span_updates", "Span<int> data=stackalloc int[]{1,3};Index last=^1;data[last]+=4;return data[last]++==7&&data[last]==8?7:0;");
        yield return Case("index_readonly_span", "ReadOnlySpan<int> data=[1,7];Index at=^1;return data[at];");
        yield return Case("index_reference", "Span<int> data=stackalloc int[]{1,2};Index at=^1;ref int item=ref data[at];item=7;return data[1];");
        yield return Case("index_qualified", "global::System.Index at=^1;ReadOnlySpan<int> data=[1,7];return data[at];");
        yield return Case("index_equality", "Index a=^1,b=new(1,true),c=1;return a.Equals(b)&&!a.Equals(c)?7:0;");
        yield return Case("range_ends", "Range r=1..^2;return r.Start.Value==1&&!r.Start.IsFromEnd&&r.End.Value==2&&r.End.IsFromEnd?7:0;");
        yield return Case("range_open_ends", "Range all=..,head=..^1,tail=1..;return all.Start.Equals(Index.Start)&&all.End.Equals(Index.End)&&head.End.Equals(Index.FromEnd(1))&&tail.End.Equals(Index.End)?7:0;");
        yield return Case("range_factories", "Range a=Range.All,b=Range.StartAt(1),c=Range.EndAt(^1);return a.Equals(..)&&b.Equals(1..)&&c.Equals(..^1)?7:0;");
        yield return Case("range_construction", "Index first=1,last=^1;Range value=new(start:first,end:last);return value.Equals(first..last)?7:0;");
        yield return Case("range_default", "Range value=default;ReadOnlySpan<int> data=[1,7];return value.Start.Value==0&&value.End.Value==0&&!value.End.IsFromEnd&&data[value].Length==0&&data[Range.All].Length==2?7:0;");
        yield return Case("range_offset_length", "Range value=1..^1;var result=value.GetOffsetAndLength(length:5);return result.Offset==1&&result.Length==3?7:0;");
        yield return Case("range_large_offsets", "Range all=..,empty=^0..^0;var a=all.GetOffsetAndLength(int.MaxValue);var b=empty.GetOffsetAndLength(int.MaxValue);return a.Offset==0&&a.Length==int.MaxValue&&b.Offset==int.MaxValue&&b.Length==0?7:0;");
        yield return Case("range_invalid_order_is_a_value", "Range value=3..1;return value.Start.Value==3&&value.End.Value==1?7:0;");
        yield return Case("range_array_independent", "int[] data=[1,7,3];Range window=1..^1;int[] result=data[window];result[0]=9;return data[1]==7&&result.Length==1&&result[0]==9?7:0;", 2);
        yield return Case("range_array_empty", "int[] data=[1,7];Range end=^0..;int[] result=data[end];return result.Length==0?7:0;", 1);
        yield return Case("range_span_writes", "Span<int> data=stackalloc int[]{1,3,9};Range window=1..^1;var result=data[window];result[0]=7;return data[1];");
        yield return Case("range_readonly_slice", "ReadOnlySpan<int> data=[1,3,7,9];Range window=1..^1;return data[window][^1];");
        yield return Case("range_index_endpoints", "ReadOnlySpan<int> data=[1,7,3];Index first=1,last=^1;return data[first..last][0]+data[..first].Length-data[last..].Length;");
        yield return Case("range_dynamic_directions", "ReadOnlySpan<int> data=[1,7,9];bool fromEnd=true;Index first=new(2,fromEnd),last=new(2,false);Range window=first..last;return data[window][0];");
        yield return Case("values_in_fields_and_tuples", "Box box=new(){At=^1,Window=1..};var saved=(box.At,box.Window);ReadOnlySpan<int> data=[1,7];return data[saved.Item2][saved.Item1];", types: "struct Box{public Index At;public Range Window;}");
        yield return Case("values_in_arrays", "Index[] positions=[0,^1];Range[] windows=[(..),(1..^1)];ReadOnlySpan<int> data=[1,7,3];return data[windows[positions[1]]][0];", 2);
        yield return Case("generic_borrowed_return", "Span<int> data=stackalloc int[]{1,3,9};var result=Cut<int>(data,1..^1);result[0]=7;return data[1];", methods: "static Span<T> Cut<T>(Span<T> source,Range range)=>source[range];");
        yield return Case("value_return", "ReadOnlySpan<int> data=[1,7,3];return data[Window()][At()];", methods: "static Range Window()=>1..^1;static Index At()=>^1;");
        yield return Case("saved_values_do_not_borrow_data", "Range window=1..;Index at=0;int[] data=[1,7];{var result=data.AsSpan()[window];if(result[at]!=7)return 1;}data=[3,7];return data[window][at];", 3);
        yield return Case("range_once_and_receiver_first", "int[] owner=[1,7,3];int trace=0;int result=Data(owner.AsSpan(),ref trace)[Window(ref trace)][0];return trace==12?result:0;", 1,
            "static Span<int> Data(Span<int> value,ref int trace){trace=trace*10+1;return value;}static Range Window(ref int trace){trace=trace*10+2;return 1..^1;}");
        yield return Case("index_once_and_receiver_first", "int[] owner=[1,7];int trace=0;int result=Data(owner.AsSpan(),ref trace)[At(ref trace)];return trace==12?result:0;", 1,
            "static Span<int> Data(Span<int> value,ref int trace){trace=trace*10+1;return value;}static Index At(ref int trace){trace=trace*10+2;return ^1;}");
        yield return Case("endpoints_in_source_order", "int trace=0;Range value=At(ref trace,1,1)..At(ref trace,2,2);return trace==12&&value.Start.Value==1&&value.End.Value==2?7:0;",
            methods: "static Index At(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("endpoint_snapshot", "ReadOnlySpan<int> data=[1,7,9];Index first=1;return data[first..(first=2)][0];");
        yield return Case("named_constructor_order", "int trace=0;Index at=new(fromEnd:End(ref trace),value:Value(ref trace));return trace==12&&at.Value==1&&at.IsFromEnd?7:0;",
            methods: "static bool End(ref int trace){trace=trace*10+1;return true;}static int Value(ref int trace){trace=trace*10+2;return 1;}");
        yield return Case("owned_elements_borrowed_slice", "Node[] data=[new(){Value=1},new(){Value=7}];Range window=1..;ReadOnlySpan<Node> view=data;return view[window][Index.Start].Value;", 3, types: "class Node{public int Value;}");
        yield return Case("position_values_are_copy_and_unmanaged", "Span<Index> positions=stackalloc Index[]{0,^1};Span<Range> windows=stackalloc Range[]{..,1..};ReadOnlySpan<int> data=[1,7];return data[windows[positions[1]]][0];");
        yield return Case("position_equality_sequences", "ReadOnlySpan<Index> a=[0,^1],b=[Index.Start,Index.FromEnd(1)];ReadOnlySpan<Range> c=[(..),(1..^1)],d=[Range.All,new Range(1,^1)];return a.SequenceEqual(b)&&c.SequenceEqual(d)?7:0;");
        yield return Case("index_custom_indexer", "Window data=default;return data[^1];", types: "struct Window{public int this[Index at]=>at.IsFromEnd&&at.Value==1?7:0;}");
        yield return Case("range_custom_indexer", "Window data=default;return data[1..^1];", types: "struct Window{public int this[Range range]=>range.Start.Value==1&&range.End.IsFromEnd?7:0;}");
        yield return Case("saved_range_reuse", "Range window=1..^1;ReadOnlySpan<int> a=[1,7,9],b=[1,3,7,9];return a[window][0]==7&&b[window][^1]==7?7:0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Position_values_match_csharp_and_preserve_resource_counts(string name, string source, int allocations)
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
    [InlineData("Index value=new(-1);return 0;")]
    [InlineData("Index value=^(-1);return 0;")]
    [InlineData("Index value=-1;return 0;")]
    [InlineData("Range value=(-1)..1;return 0;")]
    [InlineData("Range value=0..^(-1);return 0;")]
    [InlineData("Index value=^0;ReadOnlySpan<int> data=[1,7];return data[value];")]
    [InlineData("Index value=^3;ReadOnlySpan<int> data=[1,7];return data[value];")]
    [InlineData("Index value=2;int[] data=[1,7];return data[value];")]
    [InlineData("Range value=2..1;ReadOnlySpan<int> data=[1,7];return data[value].Length;")]
    [InlineData("Range value=0..3;int[] data=[1,7];return data[value].Length;")]
    [InlineData("Range value=^3..;ReadOnlySpan<int> data=[1,7];return data[value].Length;")]
    [InlineData("Range value=1..^2;value.GetOffsetAndLength(2);return 0;")]
    public void Invalid_values_and_offsets_panic_even_when_results_are_unused(string body)
    {
        var source = Source(body);
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.True(error.InnerException is ArgumentOutOfRangeException or IndexOutOfRangeException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Index at;ReadOnlySpan<int> data=[1,7];return data[at];", "", "SHP2001")]
    [InlineData("Range range;ReadOnlySpan<int> data=[1,7];return data[range].Length;", "", "SHP2001")]
    [InlineData("Index at=^true;return 0;", "", "SHP1004")]
    [InlineData("Range range=1L..2;return 0;", "", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data=[1,7];Index at=^1;data[at]=3;return 0;", "", "SHP3006")]
    [InlineData("ReadOnlySpan<int> data=[1,7];Range range=..;data[range][0]=3;return 0;", "", "SHP3006")]
    [InlineData("int[] data=[1,7];Range range=..;var view=data.AsSpan()[range];data=[9];return view[0];", "", "OWN2002")]
    [InlineData("int[] data=[1,7];Index at=^1;ref int item=ref data[at];data=[9];return item;", "", "OWN2002")]
    [InlineData("int[] data=[1,7];Range range=..;var view=data.AsSpan()[Replace(ref data)];return 0;", "static Range Replace(ref int[] data){data=[9];return ..;}", "OWN2002")]
    [InlineData("", "static ReadOnlySpan<int> Bad(Range range){int[] data=[1,7];return data.AsSpan()[range];}", "SHP3010")]
    [InlineData("", "static ReadOnlySpan<int> Bad(Range range){Span<int> data=stackalloc int[2];return data[range];}", "SHP3010")]
    public void Invalid_types_permissions_and_lifetimes_remain_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Owned_array_ranges_do_not_implicitly_clone_elements()
    {
        var compilation = FrontendTests.Compile(Source("Node[] data=[new()];Range range=..;var copy=data[range];return 0;", types: "class Node{}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3035");
    }

    [Theory]
    [InlineData("Range value=(-1)..End();return 0;")]
    [InlineData("Range value=^(-1)..End();return 0;")]
    public void Value_construction_checks_the_first_index_before_evaluating_the_second(string body)
    {
        var source = Source(body, "static int End(){int zero=0;return 1/zero;}");
        var failure = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>(failure.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.DoesNotContain("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void Facades_and_guards_are_not_granted_to_same_named_source_declarations()
    {
        var source = "namespace System{public struct Index{public static int CheckValue(int value)=>7;}}static class Program{static int Main()=>System.Index.CheckValue(-1);}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
        var syntax = FrontendTests.Compile(source.Replace("System.Index.CheckValue(-1)", "(^1).Value"));
        Assert.False(syntax.Success);
        Assert.Contains(syntax.Diagnostics, diagnostic => diagnostic.Code == "SHP3013");
    }

    [Fact]
    public void Direct_syntax_keeps_the_existing_lowering_without_loading_position_facades()
    {
        var compilation = FrontendTests.Compile(Source("Span<int> data=stackalloc int[]{1,7,9};return data[1..^1][^1];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.FullName is "System.Index" or "System.Range");
    }

    [Fact]
    public void Position_values_use_compact_inline_storage_without_borrowed_or_owned_state()
    {
        var compilation = FrontendTests.Compile(Source("Index position=^1;Range window=1..position;return window.End.Value==1?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var index = Assert.Single(compilation.Hir!.Types, type => type.FullName == "System.Index");
        var range = Assert.Single(compilation.Hir.Types, type => type.FullName == "System.Range");
        Assert.True(index.IsCopy && range.IsCopy);
        Assert.False(index.IsBorrowedValue || range.IsBorrowedValue);
        var indexLayout = TargetLayout.Get(index);
        var rangeLayout = TargetLayout.Get(range);
        Assert.Equal(4, indexLayout.Size);
        Assert.Equal(4, indexLayout.Alignment);
        Assert.Equal(8, rangeLayout.Size);
        Assert.Equal(4, rangeLayout.Alignment);
        Assert.Equal(new[] { 0, 4 }, rangeLayout.Fields.Select(field => field.Offset));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_position_values_preserve_offsets_writes_and_borrowed_returns(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("""
            Span<int> data=stackalloc int[]{1,3,9};Index at=^1;Range window=1..^1;
            var result=Cut<int>(data,window);result[at]=7;if(data[1]!=7)return 1;
            int[] owner=[1,7,9];int[] copy=owner[window];copy[0]=8;if(owner[1]!=7||copy[0]!=8)return 2;
            var bounds=Range.All.GetOffsetAndLength(int.MaxValue);Index huge=^int.MaxValue;
            return bounds.Offset==0&&bounds.Length==int.MaxValue&&huge.GetOffset(int.MinValue)==1?7:0;
            """, "static Span<T> Cut<T>(Span<T> data,Range window)=>data[window];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "positions.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("Index value=^(-1);return 7;")]
    [InlineData("Range value=1..^2;value.GetOffsetAndLength(2);return 7;")]
    [InlineData("ReadOnlySpan<int> data=[1,7];Range value=^3..;return data[value].Length;")]
    public async Task Native_invalid_position_values_keep_guards_in_release(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "invalid-position.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
