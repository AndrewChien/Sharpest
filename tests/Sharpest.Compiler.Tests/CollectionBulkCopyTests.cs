using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CollectionBulkCopyTests
{
    private static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        struct Packet{public byte Tag;public int Value;public char End;}
        static class Program{public static int Main(){
        """ + body + "}}";

    [Theory]
    [InlineData("int[]")]
    [InlineData("List<int>")]
    [InlineData("Span<int>")]
    [InlineData("ReadOnlySpan<int>")]
    public void Same_type_spreads_copy_blocks_without_add_or_element_loops(string target)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<int> source=[3,4];" + target + " result=[1,..source,9,..source];return result[1]+result[2];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instructions = compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        Assert.Equal(2, instructions.OfType<LirCollectionCopy>().Count());
        Assert.DoesNotContain(instructions, i => i is LirListAdd or LirBinary { Operator: BinaryOperator.Less });
        if (target == "List<int>")
        {
            var finish = Assert.Single(instructions.OfType<LirListInitializeCount>());
            Assert.True(Array.IndexOf(instructions, finish) > Array.FindLastIndex(instructions, i => i is LirStore or LirCollectionCopy));
        }
        else Assert.DoesNotContain(instructions, i => i is LirListInitializeCount);
        Assert.Equal(2, compilation.EmitLlvm().Split("call void @llvm.memcpy.p0.p0.i64").Length - 1);
    }

    [Fact]
    public void Fresh_list_capacity_remains_exact_after_publishing_count()
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<int> source=[3,4];List<int> result=[1,..source,9,..source];return result.Count==6&&result.Capacity==6?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Widening_keeps_conversion_loop_but_avoids_list_add()
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<byte> source=[3,4];List<int> result=[1,..source,9];return result[1]+result[2];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instructions = compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        Assert.DoesNotContain(instructions, i => i is LirCollectionCopy or LirListAdd);
        Assert.Contains(instructions, i => i is LirUnary { Operator: UnaryOperator.WidenByte });
        Assert.Single(instructions.OfType<LirListInitializeCount>());
    }

    public static IEnumerable<object[]> Values()
    {
        yield return ["list_reuse", "ReadOnlySpan<int> source=[3,4];List<int> result=[1,..source,9,..source];if(result.Count!=6)return 0;int n=result[1]+result[2];result.Add(5);if(result.Count!=7||result[6]!=5)return 0;result.RemoveRange(1,5);if(result[1]!=5)return 0;result.Clear();return result.Count+n;", 1];
        yield return ["empty_middle", "ReadOnlySpan<int> source=[];List<int> result=[3,..source,4,..source];return result.Count==2?result[0]+result[1]:0;", 1];
        yield return ["empty_only", "ReadOnlySpan<int> source=[];List<int> result=[..source];result.Add(7);return result.Count==1?result[0]:0;", 1];
        yield return ["padded_records", "ReadOnlySpan<Packet> source=[new(){Tag=3,Value=4,End='中'}];Packet[] array=[default,..source,default];List<Packet> list=[..source];Span<Packet> stack=[default,..source];return array[1].End=='中'&&list.Count==1&&list[0].Tag==3&&stack[1].End=='中'?array[1].Tag+list[0].Value:0;", 2];
        yield return ["niche_defaults", "bool?[] source={null,true,false};bool?[] array=[false,..source,null];List<bool?> list=[..source];return array[0]==false&&!array[1].HasValue&&array[2]==true&&array[3]==false&&!array[4].HasValue&&list.Count==3&&!list[0].HasValue&&list[1]==true?7:0;", 3];
        yield return ["nested_defaults", "(bool?,int)[] source={(null,3),(true,4)};(bool?,int)[] array=[(false,1),..source,(null,9)];return !array[1].Item1.HasValue&&array[2].Item1==true&&array[3].Item2==9?array[1].Item2+array[2].Item2:0;", 2];
        yield return ["default_array", "bool?[] source=new bool?[3];bool?[] array=[..source];return array.Length==3&&!source[0].HasValue&&!array[0].HasValue&&!array[1].HasValue&&!array[2].HasValue?7:0;", 2];
        foreach (var length in new[] { 0, 1, 17, 129 })
            yield return ["contents_" + length, "int[] source=new int[" + length + "];for(int i=0;i<source.Length;i++)source[i]=i*3-4;List<int> result=[1,..source,9,..source,2];if(result.Count!=source.Length*2+3)return 0;for(int i=0;i<source.Length;i++)if(result[i+1]!=source[i]||result[i+source.Length+2]!=source[i])return 0;return result[0]==1&&result[source.Length+1]==9&&result[result.Count-1]==2?7:0;", length == 0 ? 1 : 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Bulk_results_match_csharp_and_independent_interpreter(string name, string body, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "list_reuse" or "padded_records" or "niche_defaults" or "nested_defaults" or "contents_129" or "default_array")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1]), optimize }));

    [WindowsTheory]
    [InlineData("List<Empty>", "Count", false)]
    [InlineData("List<Empty>", "Count", true)]
    [InlineData("Span<Empty>", "Length", false)]
    [InlineData("Span<Empty>", "Length", true)]
    public async Task Zero_size_spreads_keep_large_lengths_without_traversing_elements(string target, string length, bool optimize)
    {
        var source = Source("Empty[] source=new Empty[2147483645];" + target + " result=[new(),..source,new()];return result." + length + "==2147483647?7:0;")
            .Replace("struct Packet", "struct Empty{}struct Packet");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "zero-sized.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_bulk_copies_preserve_all_fields_and_list_operations(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
