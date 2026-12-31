using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class JaggedArrayTests
{
    private const string Setup = "int[][] a=[[3],[4]];";
    private static string Source(string body, string methods = "") => """
        using System;
        using System.Collections.Generic;
        class Leaf { public int Value; }
        class Holder { public int[][] Values; }
        struct Empty { }
        static class Program {
            static int Sum(in int[][] values) {
                int sum=0;
                for(int i=0;i<values.Length;i++)
                    for(int j=0;j<values[i].Length;j++) sum+=values[i][j];
                return sum;
            }
            static int[] Replace(ref int[] target,int[] value) {
                int[] old=target;target=value;return old;
            }
            static ReadOnlySpan<int> First(in int[][] values)=>values[0];
            METHODS
            public static int Main(){BODY}
        }
        """.Replace("METHODS", methods).Replace("BODY", body);

    public static IEnumerable<object[]> Values()
    {
        yield return ["collection", Source(Setup+"return a[0][0]+a[1][0];"), 3, 40];
        yield return ["explicit", Source("int[][] a=new int[2][]{new int[]{3},new int[]{4}};return Sum(in a);"), 3, 40];
        yield return ["inferred", Source("var a=new[]{new[]{3},new[]{4}};return Sum(in a);"), 3, 40];
        yield return ["deep", Source("int[][][] a=[[[7]]];return a[0][0][0];"), 3, 36];
        yield return ["empty", Source("int[][] a=new int[0][];return a.Length+7;"), 0, 0];
        yield return ["empty_child", Source("int[][] a=[[],[7]];return a[1][0]+a[0].Length;"), 2, 36];
        yield return ["move", Source(Setup+"int[][] b=a;return Sum(in b);"), 3, 40];
        yield return ["replace", Source("int[][] a=[[1],[7]];a[0]=[0];return a[1][0];"), 4, 44];
        yield return ["exchange", Source("int[][] a=[[3]];int[] old=Replace(ref a[0],[4]);return old[0]+a[0][0];"), 3, 24];
        yield return ["mutate", Source("int[][] a=[[3],[1]];a[1][0]=4;return Sum(in a);"), 3, 40];
        yield return ["field", Source("Holder h=new(){Values=[[3],[4]]};return Sum(in h.Values);"), 4, 56];
        yield return ["projection", Source(Setup+"ReadOnlySpan<int> row=First(in a);return row[0]+a[1][0];"), 3, 40];
        yield return ["outer_view", Source(Setup+"ReadOnlySpan<int[]> view=a;return view[0][0]+view[1][0];"), 3, 40];
        yield return ["generic", Source("int[][] a=[[7]];return Read(in a);", "static T Read<T>(in T[][] rows)where T:unmanaged=>rows[0][0];"), 2, 20];
        yield return ["list", Source("List<int[]> a=new(2){new[]{3},new[]{4}};return a[0][0]+a[1][0];"), 3, 40];
        yield return ["inner_view", Source("int[][] a=[[1],[4]];Span<int> row=a[0];row[0]=3;return Sum(in a);"), 3, 40];
        yield return ["reverse", Source(Setup+"Span<int[]> view=a;view.Reverse();return a[0][0]+a[1][0];"), 3, 40];
        yield return ["zero_sized", Source("Empty[][] a=[new Empty[3],new Empty[2]];return a[0].Length+a[1].Length+2;"), 1, 32];
        yield return ["owned_leaf", Source("Leaf[][] a=[[new(){Value=7}]];return a[0][0].Value;"), 3, 28];
        yield return ["consume", Source("int[][] a=[[7],[9]];foreach(var row in a.IntoIter())return row[0];return 0;"), 3, 40];
        yield return ["row_reference", Source(Setup+"ref readonly int[] row=ref Row(in a,1);return row[0]+3;", "static ref readonly int[] Row(in int[][] values,int i)=>ref values[i];"), 3, 40];
        yield return ["field_origin", Source("Holder h=new(){Values=[[7]]};return Get(in h)[0];", "static ReadOnlySpan<int> Get(in Holder h)=>h.Values[0];"), 3, 36];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Jagged_values_match_csharp_and_independent_resource_counts(string name, string source, int allocations, int bytes)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source.Replace(".IntoIter()", "")));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(bytes, result.TotalAllocatedPayloadBytes);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "deep" or "exchange" or "projection" or "list" or "owned_leaf" or "consume" or "row_reference")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], row[2], row[3], optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_buffers_release_each_nested_owner_once(string name, string source, int allocations, int bytes, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var toolchain = NativeToolchain.Discover();
        using var directory = new TestDirectory();
        var stem = Path.Combine(directory.Path, name);
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", "Program.Main")]));
        NativeLlvm.EmitObject(ir, stem+".obj", optimize, compilation.Lir!.LayoutTypes);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", "/out:"+stem+".dll", stem+".obj",
                toolchain.Kernel32Path, toolchain.RuntimeLibraryPath!,
                Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!, "libvcruntime.lib"),
                "/export:run=sharpest_export_run", "/export:set_observer=sharpest_test_set_observer"]);
        Assert.True(link.ExitCode == 0, link.StandardOutput+link.StandardError);
        var live = new HashSet<nint>();
        var errors = new List<string>();
        var count = 0;
        var drops = 0;
        ulong total = 0;
        Observer observer = (kind, pointer, size) =>
        {
            if (kind == 0)
            {
                count++;
                total += size;
                if (pointer == 0 || !live.Add(pointer)) errors.Add("invalid allocation");
            }
            else if (kind == 1)
            {
                drops++;
                if (size == 0 || !live.Remove(pointer)) errors.Add("invalid release");
            }
            else errors.Add("unexpected resize");
        };
        var module = NativeLibrary.Load(stem+".dll");
        try
        {
            Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(module, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module, "run"))());
            Assert.Empty(errors);
            Assert.Empty(live);
            Assert.Equal(allocations, count);
            Assert.Equal(allocations, drops);
            Assert.Equal((ulong)bytes, total);
        }
        finally { NativeLibrary.Free(module); GC.KeepAlive(observer); }
    }

    [Theory]
    [InlineData("int[][] a=new int[2][];return 0;", "", "SHP3012")]
    [InlineData("int n=0;int[][] a=new int[n][];return 0;", "", "SHP3012")]
    [InlineData("int[][] a=default;return 0;", "", "SHP3005")]
    [InlineData("int[,] a=new int[2,2];return 0;", "", "SHP0002")]
    [InlineData("int[] row=[7];int[][] a=[row,row];return 0;", "", "OWN2001")]
    [InlineData(Setup+"int[] row=a[0];return row[0];", "", "SHP3014")]
    [InlineData(Setup+"int[][] b=a;return a[0][0];", "", "OWN2001")]
    [InlineData(Setup+"ReadOnlySpan<int> row=a[0];a[0]=[9];return row[0];", "", "OWN2002")]
    [InlineData(Setup+"ReadOnlySpan<int> row=First(in a);a=[[9]];return row[0];", "", "OWN2002")]
    [InlineData(Setup+"ReadOnlySpan<int> row=First(in a);a[1][0]=9;return row[0];", "", "OWN2002")]
    [InlineData(Setup+"ReadOnlySpan<int[]> view=a;view[0][0]=9;return 0;", "", "SHP3006")]
    [InlineData(Setup+"Span<int[]> view=a;int[] row=view[0];return row[0];", "", "SHP3014")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(){int[][] a=[[7]];return a[0];}", "SHP3010")]
    [InlineData(Setup+"int[][] b=a[..];return 0;", "", "SHP3035")]
    [InlineData(Setup+"ref readonly int[] row=ref Row(in a);a[0]=[9];return row[0];", "static ref readonly int[] Row(in int[][] values)=>ref values[0];", "OWN2002")]
    public void Invalid_initialization_moves_and_nested_borrow_escapes_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Each_row_handle_is_inline_and_borrowed_results_protect_the_outer_source()
    {
        var compilation = FrontendTests.Compile(Source(Setup+"return Sum(in a);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var outer = Assert.Single(compilation.Lir!.LayoutTypes.OfType<ArrayTypeSymbol>(), type => type.ElementType is ArrayTypeSymbol);
        Assert.Equal(16, TargetLayout.Get(outer).Size);
        Assert.Equal(16, TargetLayout.Get(outer.ElementType).Size);
        Assert.Equal(8, TargetLayout.Get(outer.ElementType).Alignment);
        Assert.False(outer.ElementType.IsCopy);
        Assert.False(outer.ElementType.HasDefaultValue);
        var source = Assert.Single(Assert.Single(compilation.Hir!.Functions, function => function.Symbol.Name == "First").Symbol.BorrowReturnSources);
        Assert.Equal(0, source.ParameterIndex);
        Assert.True(source.IsWholeSource);
        Assert.Empty(source.Fields);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
