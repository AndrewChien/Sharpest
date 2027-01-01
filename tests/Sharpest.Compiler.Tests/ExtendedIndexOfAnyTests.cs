using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ExtendedIndexOfAnyTests
{
    private static string Source(string body, string members = "", string declarations = "") =>
        "using System;using System.Collections.Generic;" + declarations + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, miss, hit) in new[] {
            ("byte", "1", "byte.MaxValue"), ("sbyte", "1", "sbyte.MinValue"),
            ("short", "1", "short.MinValue"), ("ushort", "1", "ushort.MaxValue"),
            ("char", "'a'", "'\\ud800'"), ("bool", "false", "true"),
            ("int", "1", "int.MinValue"), ("uint", "1", "uint.MaxValue"),
            ("long", "1", "long.MinValue"), ("ulong", "1", "ulong.MaxValue"),
            ("nint", "1", "nint.MinValue"), ("nuint", "1", "nuint.MaxValue"),
            ("float", "1f", "float.NaN"), ("double", "1.0", "double.NaN") })
        {
            yield return [type + "_three", Source($"{type}[] data=[{miss},{hit},{miss}];return data.AsSpan().IndexOfAny({hit},{hit},{hit});"), 1];
            yield return [type + "_values", Source($"{type}[] data=[{miss},{hit},{miss}];ReadOnlySpan<{type}> values=[{hit}];return data.AsSpan().IndexOfAny(values);"), 1];
        }
        yield return ["named_order", Source("int trace=0;int[] data=[2,1,3];int result=data.AsSpan().IndexOfAny(value2:Next(ref trace,3),value0:Next(ref trace,1),value1:Next(ref trace,2));return result==0&&trace==312?7:0;", "static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 1];
        yield return ["empty_order", Source("int trace=0;int result=ReadOnlySpan<int>.Empty.IndexOfAny(Next(ref trace,1),Next(ref trace,2),Next(ref trace,3));return result==-1&&trace==123?7:0;", "static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 0];
        yield return ["empty_values", Source("int[] data=[7];return data.AsSpan().IndexOfAny(ReadOnlySpan<int>.Empty);"), 1];
        yield return ["empty_source", Source("return ReadOnlySpan<int>.Empty.IndexOfAny(new int[]{7});"), 1];
        yield return ["values_order", Source("int trace=0;int result=GetSource(ref trace).IndexOfAny(values:GetValues(ref trace));return result==0&&trace==12?7:0;", "static ReadOnlySpan<int> GetSource(ref int trace){trace=trace*10+1;return[7];}static ReadOnlySpan<int> GetValues(ref int trace){trace=trace*10+2;return[7];}"), 0];
        yield return ["empty_values_effect", Source("int trace=0;int result=ReadOnlySpan<int>.Empty.IndexOfAny(GetValues(ref trace));return result==-1&&trace==1?7:0;", "static ReadOnlySpan<int> GetValues(ref int trace){trace++;return[7];}"), 0];
        yield return ["first_source_match", Source("int[] data=[9,3,5,7,1];int[] values=[1,7,3];return data.AsSpan().IndexOfAny(values);"), 2];
        yield return ["overlap", Source("int[] data=[1,2,3,4];ReadOnlySpan<int> view=data;return view.IndexOfAny(view[1..]);"), 1];
        yield return ["slices", Source("int[] data=[7,9,3,5,7],values=[9,7,3,5];return data.AsSpan(1,3).IndexOfAny(values.AsSpan(2,1));"), 2];
        yield return ["stack", Source("Span<int> data=stackalloc int[]{1,7};Span<int> values=stackalloc int[]{7};return data.IndexOfAny(values:values);"), 0];
        yield return ["collection", Source("int[] data=[1,7];return data.AsSpan().IndexOfAny([3,7]);"), 1];
        yield return ["temporary", Source("return Make().AsSpan().IndexOfAny(new int[]{7});", "static int[] Make()=>[1,7];"), 2];
        yield return ["list_prefix", Source("List<int> data=new(9){1,7};data.RemoveAt(1);return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data).IndexOfAny(new int[]{7});"), 2];
        yield return ["zero", Source("double[] data=[1,-0.0];return data.AsSpan().IndexOfAny(new double[]{0.0});"), 2];
        yield return ["after_search", Source("int[] data=[1,7],values=[7];int result=data.AsSpan().IndexOfAny(values);data=[3];values=[4];return result+data[0]+values[0];"), 4];
        yield return ["generic_owner", Source("Query<bool> query=default;int[] data=[1,7];return query.Read(data,[7]);", declarations: "struct Query<T>{public readonly int Read(ReadOnlySpan<int> data,ReadOnlySpan<int> values)=>data.IndexOfAny(values);}"), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Searches_match_csharp_without_query_allocations(string name, string source, int allocations)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(1,2,true);", "SHP1004")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(new long[]{7});", "SHP1004")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(value2:1,value0:2,value2:3);", "SHP3045")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(value2:1,2,3);", "SHP3045")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(wrong:data);", "SHP3045")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(ref data);", "SHP3045")]
    [InlineData("int[] data=[7];return data.AsSpan().IndexOfAny(1,2,Replace(ref data));", "OWN2002")]
    [InlineData("int[] data=[7];ReadOnlySpan<int> view=data;return view.IndexOfAny(Change(ref data));", "OWN2002")]
    [InlineData("int[] data=[7];ReadOnlySpan<int> view=data;return view.IndexOfAny(Mutate(data));", "OWN2002")]
    public void Invalid_shapes_types_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "static int Replace(ref int[] data){data=[3];return 3;}static int[] Change(ref int[] data){data=[3];return[7];}static ReadOnlySpan<int> Mutate(Span<int> data){data[0]=3;return[7];}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_scalar_widths_vector_boundaries_and_needle_order_match(bool optimize)
    {
        var body = "";
        int error = 0;
        foreach (var (type, hit) in new[] { ("byte", "byte.MaxValue"), ("char", "'\\ud800'"), ("bool", "true"), ("int", "int.MinValue"), ("ulong", "ulong.MaxValue"), ("float", "float.NaN"), ("double", "double.NaN") })
        {
            var zero = type == "char" ? "'\\0'" : type == "bool" ? "false" : "0";
            body += "{" + $"{type}[] data=new {type}[65];{type}[] values=[{zero},{hit}];" +
                $"if(data.AsSpan().IndexOfAny(ReadOnlySpan<{type}>.Empty)!=-1||ReadOnlySpan<{type}>.Empty.IndexOfAny(values)!=-1)return {++error};" +
                $"for(int sample=0;sample<lengths.Length;sample++){{int n=lengths[sample];for(int i=0;i<n;i++){{data[i]={hit};ReadOnlySpan<{type}> view=data;" +
                $"if(view[..n].IndexOfAny({zero},{zero},{hit})!=0||view[..n].IndexOfAny(values)!=0)return {++error};" +
                $"if(view[..n].IndexOfAny({hit},{hit},{hit})!=i||view[..i].IndexOfAny({hit},{hit},{hit})!=-1)return {++error};" +
                $"if(view[i..n].IndexOfAny(values.AsSpan(1))!=0||view[..i].IndexOfAny(values.AsSpan(1))!=-1)return {++error};data[i]={zero};}}}}" + "}";
        }
        var source = Source("int[] lengths=[0,1,2,3,4,5,7,8,9,15,16,17,31,32,33,65];" + body + "int[] order=[9,3,5,7,1];return order.AsSpan().IndexOfAny(new int[]{1,7,3})==1?0:99;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "extended-search.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Both_views_and_the_third_scalar_require_initialization(int missing)
    {
        var location = new SourceLocation("search.sp", 1, 1);
        var type = new SpanTypeSymbol(TypeSymbol.Int, true);
        var source = new Slot(0, "source", type, location);
        var values = new Slot(1, "values", type, location);
        var third = new Slot(2, "third", TypeSymbol.Int, location);
        var result = new Slot(3, "result", TypeSymbol.Int, location);
        var main = new FunctionSymbol(0, "Main", "Program", TypeSymbol.Int, [], location);
        var block = new LirBlock(0) { Terminator = new LirReturn(Operand.Int(0), location) };
        foreach (var slot in new[] { source, values, third }.Where(slot => slot.Id != missing)) block.Instructions.Add(new LirDefault(slot, location));
        block.Instructions.Add(missing == 2
            ? new LirIndexOfAny(result, new(source, []), Operand.Int(0), Operand.Int(1), location, Operand.From(third))
            : new LirIndexOfAnyValues(result, new(source, []), new(values, []), location));
        var diagnostics = new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main, [source, values, third, result], [block])], main, []), diagnostics);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Code == "SHP2001");
    }

    [Fact]
    public void Search_helpers_are_emitted_on_demand_without_heap_calls()
    {
        var unused = FrontendTests.Compile(Source("return 0;"));
        Assert.True(unused.Success, string.Join("\n", unused.Diagnostics));
        Assert.DoesNotContain("@sharpest_index_of_any", unused.EmitLlvm());
        var used = FrontendTests.Compile(Source("ReadOnlySpan<char> data=['a','b','c'];return data.IndexOfAny(['b'])+data.IndexOfAny('x','y','c');"));
        Assert.True(used.Success, string.Join("\n", used.Diagnostics));
        var llvm = used.EmitLlvm();
        Assert.Contains("@sharpest_index_of_any_values_i16", llvm);
        Assert.Contains("@sharpest_index_of_any3_i16", llvm);
        Assert.DoesNotContain("@sharpest_index_of_any_i16", llvm);
        Assert.DoesNotContain("@HeapAlloc", llvm);
        Assert.DoesNotContain("@HeapFree", llvm);
    }

    [WindowsTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Native_both_inputs_stay_inside_readonly_guarded_ranges(bool optimize, bool reverse)
    {
        var source = "using System;static class Api{" + string.Concat(new[] { ("Byte", "byte"), ("Char", "char"), ("Double", "double") }
            .Select(pair => $"public static int {pair.Item1}(ReadOnlySpan<{pair.Item2}> source,ReadOnlySpan<{pair.Item2}> values)=>source.{(reverse ? "LastIndexOfAny" : "IndexOfAny")}(values);")) + "}";
        var compilation = Compilation.CreateLibrary(new SourceFile("guarded-search.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "guarded-search.dll"),
            [new("bytes", "Api.Byte"), new("chars", "Api.Char"), new("doubles", "Api.Double")], optimize);
        nint module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            foreach (var (name, width) in new[] { ("bytes", 1), ("chars", 2), ("doubles", 8) })
            {
                var search = Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module, name));
                var page = Environment.SystemPageSize;
                var data = VirtualAlloc(0, (nuint)(page * 3), 0x3000, 0x04);
                var values = VirtualAlloc(0, (nuint)(page * 3), 0x3000, 0x04);
                Assert.NotEqual(0, data);
                Assert.NotEqual(0, values);
                try
                {
                    foreach (var memory in new[] { data, values })
                    {
                        Assert.True(VirtualProtect(memory, (nuint)page, 0x01, out _));
                        Assert.True(VirtualProtect(memory + page * 2, (nuint)page, 0x01, out _));
                    }
                    foreach (var length in new[] { 0, 1, 16 / width - 1, 16 / width, 16 / width + 1, 32 / width + 1 }.Distinct())
                    foreach (var count in new[] { 0, 1, 3, 5 })
                    foreach (var atEnd in new[] { false, true })
                    {
                        var input = data + page + (atEnd ? page - length * width : width);
                        var needles = values + page + (atEnd ? page - count * width : width);
                        Assert.True(VirtualProtect(data + page, (nuint)page, 0x04, out _));
                        Assert.True(VirtualProtect(values + page, (nuint)page, 0x04, out _));
                        for (var i = 0; i < length * width; i++) Marshal.WriteByte(input, i, 0x33);
                        for (var i = 0; i < count * width; i++) Marshal.WriteByte(needles, i, 0x11);
                        void Write(nint pointer, int index, int value)
                        {
                            if (width == 1) Marshal.WriteByte(pointer, index, (byte)value);
                            else if (width == 2) Marshal.WriteInt16(pointer, index * 2, (short)value);
                            else Marshal.WriteInt64(pointer, index * 8, BitConverter.DoubleToInt64Bits(value));
                        }
                        if (length > 0 && count > 0)
                        {
                            Write(input, length - 1, 7);
                            Write(needles, 0, 7);
                            if (count > 1) { Write(input, 0, 9); Write(needles, count - 1, 9); }
                        }
                        var before = new byte[length * width];
                        var beforeValues = new byte[count * width];
                        Marshal.Copy(input, before, 0, before.Length);
                        Marshal.Copy(needles, beforeValues, 0, beforeValues.Length);
                        Assert.True(VirtualProtect(data + page, (nuint)page, 0x02, out _));
                        Assert.True(VirtualProtect(values + page, (nuint)page, 0x02, out _));
                        Assert.Equal(length == 0 || count == 0 ? -1 : reverse ? length - 1 : count > 1 ? 0 : length - 1, search(input, length, needles, count));
                        var after = new byte[before.Length];
                        var afterValues = new byte[beforeValues.Length];
                        Marshal.Copy(input, after, 0, after.Length);
                        Marshal.Copy(needles, afterValues, 0, afterValues.Length);
                        Assert.Equal(before, after);
                        Assert.Equal(beforeValues, afterValues);
                    }
                    Assert.Equal(-1, search(data, 0, values, 0));
                    Assert.Equal(-1, search(data + page, 1, values, 0));
                    Assert.Equal(-1, search(data, 0, values + page, 1));
                }
                finally { Assert.True(VirtualFree(data, 0, 0x8000)); Assert.True(VirtualFree(values, 0, 0x8000)); }
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Search(nint source, int length, nint values, int count);
    [DllImport("kernel32", SetLastError = true)] private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualFree(nint address, nuint size, uint type);
}
