using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListAddRangeTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        class Leaf{public int Value;}
        class Bucket{public List<int> A;public List<int> B;}
        struct Packet{public byte Tag;public int Value;public char End;}
        struct Empty{}
        static class Program{
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array_reserved", "int[] source={3,4};List<int> values=new(8){1};values.AddRange(source);return values.Count==3?values[1]+values[2]:0;", 2, 0];
        yield return ["list_growth", "List<int> source=new(2){3,4};List<int> values=new(1){1};values.AddRange(collection:source);return source.Count==2&&values.Count==3?values[1]+values[2]:0;", 2, 1];
        yield return ["readonly_span", "ReadOnlySpan<int> source=[3,4];List<int> values=new();values.AddRange(source);return values[0]+values[1];", 1, 0];
        yield return ["mutable_span", "Span<int> source=stackalloc int[]{3,4};List<int> values=new(2);values.AddRange(source);source[0]=9;return values[0]+values[1];", 1, 0];
        yield return ["collection_argument", "List<int> values=new();values.AddRange([3,4]);return values[0]+values[1];", 1, 0];
        yield return ["empty", "int[] source={};List<int> values=new();values.AddRange(source);return values.Count+values.Capacity+7;", 0, 0];
        yield return ["clear_reuse", "ReadOnlySpan<int> source=[3,4];List<int> values=new(4);values.AddRange(source);values.Clear();values.AddRange(source);return values[0]+values[1];", 1, 0];
        yield return ["self_growth", "List<int> values=new(2){3,4};values.AddRange(values);return values.Count==4&&values[0]==3&&values[1]==4?values[2]+values[3]:0;", 1, 1];
        yield return ["self_reserved", "List<int> values=new(4){3,4};values.AddRange((values));return values.Count==4?values[2]+values[3]:0;", 1, 0];
        yield return ["self_empty", "List<int> values=new();values.AddRange(values);return values.Count+values.Capacity+7;", 0, 0];
        yield return ["nullable", "bool?[] source={null,true,false};List<bool?> values=new(1){false};values.AddRange(source);return values.Count==4&&values[0]==false&&!values[1].HasValue&&values[2]==true&&values[3]==false?7:0;", 2, 1];
        yield return ["padded", "Packet[] source={new(){Tag=3,Value=4,End='中'}};List<Packet> values=new(1);values.AddRange(source);return values[0].End=='中'?values[0].Tag+values[0].Value:0;", 2, 0];
        yield return ["ref_target", "ReadOnlySpan<int> source=[3,4];List<int> values=new();Append(ref values,source);return values[0]+values[1];", 1, 0,
            "static void Append(ref List<int> values,ReadOnlySpan<int> source){values.AddRange(source);}"];
        yield return ["generic", "int[] source={3,4};List<int> values=new();Append(ref values,source);return values[0]+values[1];", 2, 0,
            "static void Append<T>(ref List<T> values,T[] source) where T:unmanaged{values.AddRange(source);}"];
        yield return ["readonly_source", "List<int> source=new(2){3,4};List<int> values=new();Append(ref values,in source);return source.Count==2?values[0]+values[1]:0;", 2, 0,
            "static void Append(ref List<int> values,in List<int> source){values.AddRange(source);}"];
        yield return ["field_self", "Bucket bucket=new(){A=new(2){3,4},B=new()};bucket.A.AddRange(bucket.A);return bucket.A.Count==4?bucket.A[2]+bucket.A[3]:0;", 2, 1];
        yield return ["sibling_fields", "Bucket bucket=new(){A=new(1){1},B=new(2){3,4}};bucket.A.AddRange(bucket.B);return bucket.B.Count==2?bucket.A[1]+bucket.A[2]:0;", 3, 1];
        yield return ["order", "int trace=0;List<int> values=new(1){1};Get(ref values,ref trace).AddRange(Input(ref trace));return trace==12?values[1]+values[2]:0;", 2, 1,
            "static ref List<int> Get(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int[] Input(ref int trace){trace=trace*10+2;return new[]{3,4};}"];
        yield return ["zero_size", "Empty[] source={new(),new()};List<Empty> values=new(1){new()};values.AddRange(source);values.AddRange(values);return values.Count+1;", 0, 0];
        yield return ["last_use", "List<int> values=new(1){3};ref int item=ref CollectionsMarshal.AsSpan(values)[0];int old=item;values.AddRange(new[]{4});return old+values[1];", 2, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void AddRange_values_and_resources_match_shared_semantics(string name, string body, int allocations, int resizes, string helpers = "")
    {
        _ = name;
        var source = Source(body, helpers);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
    }

    [Theory]
    [InlineData("List<int> a=new();a.AddRange();return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.AddRange(source:new[]{1});return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();int[] source={1};a.AddRange(ref source);return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.AddRange(7);return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.AddRange(new byte[]{1});return 0;", "", "SHP1004")]
    [InlineData("List<char> a=new();a.AddRange(\"ab\");return 0;", "", "SHP3024")]
    [InlineData("List<Leaf> a=new();Leaf[] source={new(){Value=7}};a.AddRange(source);return 0;", "", "SHP3057")]
    [InlineData("List<int> a;int[] source={1};a.AddRange(source);return 0;", "", "SHP2001")]
    [InlineData("List<int> a=new();int[] source;a.AddRange(source);return 0;", "", "SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.AddRange(new[]{1});return 0;", "", "OWN2001")]
    [InlineData("return 0;", "static void Bad(in List<int> a){a.AddRange(new[]{1});}", "SHP3006")]
    [InlineData("List<int> a=new(1){1};ref int item=ref a[0];a.AddRange(new[]{2});return item;", "", "OWN2002")]
    [InlineData("List<int> a=new(1){1};var view=CollectionsMarshal.AsSpan(a);a.AddRange(view);return 0;", "", "OWN2002")]
    [InlineData("List<int> a=new(1){1};a.AddRange(Mutate(ref a));return 0;", "static int[] Mutate(ref List<int> a){a.Clear();return new[]{2};}", "OWN2002")]
    [InlineData("return 0;", "static void Bad<T>(ref List<T> a,T[] source){a.AddRange(source);}", "SHP3057")]
    public void Invalid_arguments_ownership_and_conflicting_sources_are_rejected(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "array_reserved" or "self_growth" or "self_reserved" or "nullable" or "padded" or "order" or "sibling_fields")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], row.Length > 4 ? (string)row[4] : ""), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_AddRange_preserves_prefix_and_appended_values(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Native_self_append_reuses_capacity_or_reads_the_forcibly_relocated_prefix(bool enough, bool optimize)
    {
        var source = Source("List<int> values=new(" + (enough ? 4 : 2) + "){3,4};values.AddRange(values);return values.Count==4&&values[0]==3&&values[1]==4?values[2]+values[3]:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]));
        const string realloc = "%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)";
        Assert.Contains(realloc, ir);
        // Allocate before freeing to guarantee a distinct new address. Poison the
        // old two-element prefix so a stale post-reserve read cannot pass by luck.
        ir = ir.Replace(realloc, """
            %resized = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)
            call void @llvm.memcpy.p0.p0.i64(ptr %resized, ptr %object, i64 8, i1 false)
            store i64 0, ptr %object
            %released_old = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)
            """);
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "observed.obj");
        var libraryPath = Path.Combine(directory.Path, "observed.dll");
        NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var startup = NativeCpuStartup.Emit(objectPath, library: true, optimize);
        var arguments = new List<string> { "/nologo", "/machine:x64", "/dll", startup is null ? "/noentry" : "/entry:sharpest_dll_entry", "/nodefaultlib", $"/out:{libraryPath}", objectPath,
            toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary(), "/export:run=sharpest_export_run", "/export:set_observer=sharpest_test_set_observer" };
        if (startup is not null) arguments.Add(startup);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        var events = new List<int>();
        var errors = new List<string>();
        nint live = 0, old = 0;
        Observer observer = (kind, pointer, size) =>
        {
            events.Add(kind);
            if (kind == 0) { if (pointer == 0 || live != 0 || size != (enough ? 16UL : 8UL)) errors.Add("allocation"); live = pointer; }
            else if (kind == 3) { if (pointer != live || size != 16) errors.Add("reserve"); old = pointer; }
            else if (kind == 4) { if (pointer == 0 || pointer == old || size != 16) errors.Add("relocation"); live = pointer; }
            else if (kind == 1) { if (pointer != live || size == 0) errors.Add("free"); live = 0; }
            else errors.Add("unexpected event");
        };
        var handle = NativeLibrary.Load(libraryPath);
        try
        {
            Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))());
            Assert.Empty(errors);
            Assert.Equal(0, live);
            Assert.Equal(enough ? new[] { 0, 1 } : new[] { 0, 3, 4, 1 }, events);
        }
        finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Zero_size_batches_check_overflow_without_traversing_elements(bool overflow, bool optimize)
    {
        var body = overflow
            ? "Empty[] source=new Empty[1073741824];List<Empty> values=new();values.AddRange(source);values.AddRange(values);return 0;"
            : "Empty[] source=new Empty[2147483646];List<Empty> values=new();values.AddRange(source);values.AddRange(new Empty[1]);return values.Count==2147483647&&values.Capacity==2147483647?7:0;";
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "zero-sized.exe"), optimize);
        Assert.Equal(overflow ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
