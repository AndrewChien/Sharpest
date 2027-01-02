using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListTrimExcessTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;using System.Runtime.InteropServices;class Leaf{public int Key;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, int resizes = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations, resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("shrink_prefix", "List<int> values=new(16){1,7};values.TrimExcess();return values.Count==2&&values.Capacity==2&&values[0]==1&&values[1]==7?7:0;");
        yield return Case("full", "List<int> values=new(2){1,7};values.TrimExcess();return values.Capacity==2&&values[1]==7?7:0;", resizes: 0);
        yield return Case("dense", "List<int> values=new(10);for(int i=0;i<9;i++)values.Add(i);values.TrimExcess();return values.Capacity==10&&values.Count==9?7:0;", resizes: 0);
        yield return Case("empty", "List<int> values=new();values.TrimExcess();return values.Capacity==0?7:0;", 0, 0);
        yield return Case("release_empty", "List<int> values=new(9);values.TrimExcess();values.TrimExcess();return values.Count==0&&values.Capacity==0?7:0;", resizes: 0);
        yield return Case("small_capacity_rounding", "List<int> values=new(1);values.TrimExcess();return values.Capacity==1?7:0;", resizes: 0);
        yield return Case("cleared_and_reused", "List<int> values=new(9){7};values.Clear();values.TrimExcess();values.Add(7);return values.Count==1&&values.Capacity==4?7:0;", 2, 0);
        yield return Case("owned_objects", "List<Leaf> values=new(9){new(){Key=1},new(){Key=7}};values.TrimExcess();values.RemoveAt(0);List<Leaf> moved=values;return moved.Capacity==2&&moved.Count==1?moved[0].Key:0;", 3);
        yield return Case("owned_struct", "List<Row> values=new(9){new(){Item=new(){Key=7},Tag=3}};values.TrimExcess();return values.Capacity==1&&values[0].Tag==3?values[0].Item.Key:0;", 2, types: "struct Row{public Leaf Item;public int Tag;}");
        yield return Case("owned_arrays", "List<int[]> values=new(9){new int[]{1,7}};values.TrimExcess();return values.Capacity==1?values[0][1]:0;", 2);
        yield return Case("owned_strings", "List<string> values=new(9){$\"{7}\"};values.TrimExcess();return values.Capacity==1&&values[0]==\"7\"?7:0;", 2);
        yield return Case("owned_clear_release", "List<Leaf> values=new(9){new(){Key=1}};values.Clear();values.TrimExcess();values.Add(new(){Key=7});return values[0].Key;", 4, 0);
        yield return Case("nullable_niche", "List<bool?> values=new(9){true,null,false};values.TrimExcess();return values.Count==3&&values.Capacity==3&&values[1] is null&&!values[2].Value?7:0;");
        yield return Case("wide_copy", "List<Row> values=new(9){new(){Key=7,A=11,B=13,C=17,D=19}};values.TrimExcess();return values.Capacity==1&&values[0].D==19?(int)values[0].Key:0;", types: "struct Row{public long Key,A,B,C,D;}");
        yield return Case("nonempty_delegate", "List<Func<int>> values=new(9){static()=>7};values.TrimExcess();return values.Capacity==1?values[0]():0;");
        yield return Case("zero_size", "List<Unit> values=new(9){new(),new()};values.TrimExcess();values.TrimExcess();return values.Count==2&&values.Capacity==2?7:0;", 0, 0, types: "struct Unit{}");
        yield return Case("zero_size_clear", "List<Unit> values=new(9){new()};values.Clear();values.TrimExcess();values.Add(new());return values.Count==1&&values.Capacity==4?7:0;", 0, 0, types: "struct Unit{}");
        yield return Case("generic_owning", "List<Leaf> values=new(9){new(){Key=7}};Trim(ref values);return values.Capacity==1?values[0].Key:0;", 2, methods: "static void Trim<T>(ref List<T> values)=>values.TrimExcess();");
        yield return Case("owner_field", "Shelf shelf=new(){Values=new(9){new(){Key=7}}};shelf.Values.TrimExcess();return shelf.Values.Capacity==1?shelf.Values[0].Key:0;", 3, types: "class Shelf{public List<Leaf> Values;}");
        yield return Case("partial_owner", "Shelf shelf=new(){Values=new(9){new(){Key=7}},Other=new(){Key=3}};Leaf moved=shelf.Other;shelf.Values.TrimExcess();return shelf.Values[0].Key==7&&moved.Key==3?7:0;", 4, types: "class Shelf{public List<Leaf> Values;public Leaf Other;}");
        yield return Case("early_return", "List<Leaf> values=new(9){new(){Key=7}};values.TrimExcess();if(values.Count==1)return values[0].Key;return 0;", 2);
        yield return Case("last_borrow_use", "List<int> values=new(9){7};Span<int> span=CollectionsMarshal.AsSpan(values);ref readonly int read=ref span[0];int before=read;values.TrimExcess();return values[0]==before?7:0;");
        yield return Case("receiver_once", "List<int> values=new(9){7};int calls=0;Once(ref values,ref calls).TrimExcess();return calls==1&&values.Capacity==1?values[0]:0;", methods: "static ref List<int> Once(ref List<int> values,ref int calls){calls++;return ref values;}");
        yield return Case("temporary", "Make().TrimExcess();return 7;", methods: "static List<int> Make()=>new(9){7};");
        yield return Case("grow_after_trim", "List<int> values=new(9){1,7};values.TrimExcess();values.Add(9);return values.Capacity==4&&values.Count==3&&values[1]==7?7:0;", resizes: 2);
        yield return Case("into_array_after_trim", "List<int> values=new(9){1,7};values.TrimExcess();int[] array=values.IntoArray();return array[1];");
        yield return Case("user_method", "Other value=default;return value.TrimExcess();", 0, 0, types: "struct Other{public readonly int TrimExcess()=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Prefix_capacity_and_resources_match_csharp(string name, string source, int allocations, int resizes)
    {
        // IntoArray is Sharpest's consuming conversion; C# ToArray yields the same values here.
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source.Replace(".IntoArray()", ".ToArray()")));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Rounding_and_strict_threshold_match_fixed_csharp()
    {
        var body = new StringBuilder();
        var expectedResizes = 0;
        var expectedAllocations = 0;
        foreach (var capacity in new[] { 0, 1, 2, 3, 4, 9, 10, 11, 16, 19, 20 })
        {
            var threshold = capacity * 9 / 10;
            foreach (var count in new[] { 0, Math.Max(0, threshold - 1), threshold, Math.Min(capacity, threshold + 1), capacity }.Distinct())
            {
                var trim = count < threshold;
                if (capacity > 0) expectedAllocations++;
                if (trim && count > 0) expectedResizes++;
                body.Append($"{{List<int> values=new({capacity});for(int i=0;i<{count};i++)values.Add(i);values.TrimExcess();if(values.Count!={count}||values.Capacity!={(trim ? count : capacity)})return 1;}}");
            }
        }
        var source = Source(body + "return 7;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(expectedAllocations, result.AllocationCount);
        Assert.Equal(expectedAllocations, result.DropCount);
        Assert.Equal(expectedResizes, result.ReallocationCount);
    }

    [Theory]
    [InlineData("List<int> values=new();values.TrimExcess(1);return 0;", "", "SHP3015")]
    [InlineData("List<int> values=new();values.TrimExcess<int>();return 0;", "", "SHP3015")]
    [InlineData("List<int> values=new();int x=values.TrimExcess();return x;", "", "SHP1004")]
    [InlineData("List<int> values;values.TrimExcess();return 0;", "", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;values.TrimExcess();return 0;", "", "OWN2001")]
    [InlineData("List<int> values=new(9){7};ref int read=ref values[0];values.TrimExcess();return read;", "", "OWN2002")]
    [InlineData("List<int> values=new(1){7};ref readonly int read=ref values[0];values.TrimExcess();return read;", "", "OWN2002")]
    [InlineData("List<int> values=new(9){7};Span<int> span=CollectionsMarshal.AsSpan(values);values.TrimExcess();return span[0];", "", "OWN2002")]
    [InlineData("return 0;", "static void Bad(in List<int> values)=>values.TrimExcess();", "SHP3006")]
    [InlineData("List<int> values=new();ref readonly List<int> read=ref values;read.TrimExcess();return 0;", "", "SHP3006")]
    public void Invalid_shapes_and_conflicting_relocation_borrows_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Trim_requests_only_the_live_prefix_and_empty_trim_releases_before_reuse()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(16){1,7};values.TrimExcess();values.Clear();values.TrimExcess();values.Add(9);return values[0]==9?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.Equal(1, result.ReallocationCount);
        Assert.Equal(80, result.TotalAllocatedPayloadBytes);
        Assert.Equal(8, result.TotalReallocatedPayloadBytes);
        Assert.Equal(64, result.PeakLivePayloadBytes);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_trim_preserves_owned_prefixes_reuse_and_large_zero_size_thresholds(bool optimize)
    {
        var source = Source("""
            List<Leaf> owned=new(9){new(){Key=1},new(){Key=7}};Trim(ref owned);if(owned.Count!=2||owned.Capacity!=2||owned[1].Key!=7)return 1;
            owned.Clear();owned.TrimExcess();if(owned.Capacity!=0)return 2;owned.Add(new(){Key=7});
            List<bool?> flags=new(9){true,null,false};flags.TrimExcess();if(flags.Capacity!=3||flags[1] is not null||flags[2].Value)return 3;
            List<Func<int>> readers=new(9){static()=>7};readers.TrimExcess();if(readers.Capacity!=1||readers[0]()!=7)return 4;
            List<int> dense=new(10);for(int i=0;i<9;i++)dense.Add(i);dense.TrimExcess();if(dense.Capacity!=10)return 5;
            List<Unit> units=new(int.MaxValue){new(),new()};units.TrimExcess();if(units.Capacity!=2||units.Count!=2)return 6;
            units.Clear();units.TrimExcess();if(units.Capacity!=0)return 8;return owned[0].Key;
            """, "static void Trim<T>(ref List<T> values)=>values.TrimExcess();", "struct Unit{}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "list-trim.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_shrink_installs_relocated_storage_and_failure_terminates(bool failure)
    {
        var source = Source("List<Leaf> values=new(9){new(){Key=1},new(){Key=7}};values.TrimExcess();if(values.Capacity!=2||values[0].Key!=1||values[1].Key!=7)return 1;values.Clear();values.TrimExcess();return values.Count==0&&values.Capacity==0?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        const string realloc = "%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)";
        Assert.Contains(realloc, ir);
        // This fixture only shrinks a nonempty buffer: %size bytes fit in the old allocation.
        ir = ir.Replace(realloc, failure ? "%resized = inttoptr i64 0 to ptr" : """
            %resized = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)
            call void @llvm.memcpy.p0.p0.i64(ptr %resized, ptr %object, i64 %size, i1 false)
            store i64 0, ptr %object
            %released_old = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)
            """).Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("ptr allocptr %object", "ptr %object");
        if (!ir.Contains("declare void @llvm.memcpy.p0.p0.i64("))
            ir += "\ndeclare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)\n";
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "trim.obj");
        var executable = Path.Combine(directory.Path, "trim.exe");
        NativeLlvm.EmitObject(ir, objectPath, optimize: true, compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var startup = NativeCpuStartup.Emit(objectPath, library: false, optimize: true);
        var arguments = new List<string> { "/nologo", "/machine:x64", "/subsystem:console", startup is null ? "/entry:sharpest_entry" : "/entry:sharpest_runtime_entry", "/nodefaultlib", $"/out:{executable}", objectPath, toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary() };
        if (startup is not null) arguments.Add(startup);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        Assert.Equal(failure ? 70 : 7, (await ProcessRunner.RunAsync(executable, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
