using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListInsertRangeTests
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
        yield return ["array_reserved", "int[] source={3,4};List<int> values=new(8){1,9};values.InsertRange(1,source);return values.Count==4&&values[0]==1&&values[3]==9?values[1]+values[2]:0;", 2, 0];
        yield return ["list_growth", "List<int> source=new(2){3,4};List<int> values=new(2){1,9};values.InsertRange(collection:source,index:1);return source.Count==2&&values.Count==4&&values[0]==1&&values[3]==9?values[1]+values[2]:0;", 2, 1];
        yield return ["readonly_span", "ReadOnlySpan<int> source=[3,4];List<int> values=new(2);values.InsertRange(0,source);return values[0]+values[1];", 1, 0];
        yield return ["mutable_span", "Span<int> source=stackalloc int[]{3,4};List<int> values=new(4){1,9};values.InsertRange(1,source);source[0]=0;return values[1]+values[2];", 1, 0];
        yield return ["collection_argument", "List<int> values=new();values.InsertRange(default,[3,4]);return values[0]+values[1];", 1, 0];
        yield return ["empty", "int[] source={};List<int> values=new(2){3,4};values.InsertRange(1,source);return values.Count==2&&values.Capacity==2?values[0]+values[1]:0;", 1, 0];
        yield return ["empty_target", "int[] source={3,4};List<int> values=new();values.InsertRange(0,source);return values[0]+values[1];", 2, 0];
        yield return ["clear_reuse", "ReadOnlySpan<int> source=[3,4];List<int> values=new(4){9};values.InsertRange(0,source);values.Clear();values.InsertRange(0,source);return values[0]+values[1];", 1, 0];
        yield return ["nullable", "bool?[] source={null,true,false};List<bool?> values=new(1){false};values.InsertRange(0,source);return values.Count==4&&!values[0].HasValue&&values[1]==true&&values[2]==false&&values[3]==false?7:0;", 2, 1];
        yield return ["padded", "Packet[] source={new(){Tag=3,Value=4,End='中'}};List<Packet> values=new(1){new(){Tag=9,Value=11,End='尾'}};values.InsertRange(0,source);return values[0].End=='中'&&values[1].Tag==9&&values[1].Value==11&&values[1].End=='尾'?values[0].Tag+values[0].Value:0;", 2, 1];
        yield return ["generic", "int[] source={3,4};List<int> values=new();Insert(ref values,source);return values[0]+values[1];", 2, 0,
            "static void Insert<T>(ref List<T> values,T[] source) where T:unmanaged{values.InsertRange(index:0,collection:source);}"];
        yield return ["readonly_source", "List<int> source=new(2){3,4};List<int> values=new(1){9};Insert(ref values,in source);return source.Count==2&&values[2]==9?values[0]+values[1]:0;", 2, 1,
            "static void Insert(ref List<int> values,in List<int> source){values.InsertRange(0,source);}"];
        yield return ["ref_target", "int[] source={3,4};List<int> values=new();Insert(ref values,source);return values[0]+values[1];", 2, 0,
            "static void Insert(ref List<int> values,ReadOnlySpan<int> source){values.InsertRange(0,source);}"];
        yield return ["field_self", "Bucket bucket=new(){A=new(2){3,4},B=new()};bucket.A.InsertRange(1,bucket.A);return bucket.A.Count==4&&bucket.A[0]==3&&bucket.A[3]==4?bucket.A[1]+bucket.A[2]:0;", 2, 1];
        yield return ["sibling_fields", "Bucket bucket=new(){A=new(2){1,9},B=new(2){3,4}};bucket.A.InsertRange(1,bucket.B);return bucket.B.Count==2&&bucket.A[0]==1&&bucket.A[3]==9?bucket.A[1]+bucket.A[2]:0;", 3, 1];
        yield return ["index_snapshot", "int index=0;List<int> values=new(3){9};values.InsertRange(index,Input(ref index));return index==1&&values[2]==9?values[0]+values[1]:0;", 2, 0,
            "static int[] Input(ref int index){index=1;return new[]{3,4};}"];
        const string trace = "static ref List<int> Get(ref List<int> values,ref int trace){trace=1;return ref values;}static int At(ref int trace,int digit){trace=trace*10+digit;return 1;}static int[] Input(ref int trace,int digit){trace=trace*10+digit;return new[]{3,4};}";
        yield return ["order", "int trace=0;List<int> values=new(2){1,9};Get(ref values,ref trace).InsertRange(At(ref trace,2),Input(ref trace,3));return trace==123&&values[0]==1&&values[3]==9?values[1]+values[2]:0;", 2, 1, trace];
        yield return ["reverse_order", "int trace=0;List<int> values=new(2){1,9};Get(ref values,ref trace).InsertRange(collection:Input(ref trace,2),index:At(ref trace,3));return trace==123&&values[0]==1&&values[3]==9?values[1]+values[2]:0;", 2, 1, trace];
        yield return ["target_count", "List<int> values=new(1){1};values.InsertRange(values.Count,new[]{3,4});return values[0]==1?values[1]+values[2]:0;", 2, 1];
        yield return ["last_use", "List<int> values=new(1){3};ref int item=ref CollectionsMarshal.AsSpan(values)[0];int old=item;values.InsertRange(0,new[]{4});return old+values[0];", 2, 1];
        yield return ["change_source_before_view", "List<int> source=new(2){9};List<int> values=new(2);values.InsertRange(Change(ref source),source);return values[0]+values[1];", 2, 0,
            "static int Change(ref List<int> source){source.Clear();source.Add(3);source.Add(4);return 0;}"];
        yield return ["zero_size", "Empty[] source={new(),new()};List<Empty> values=new(1){new()};values.InsertRange(1,source);values.InsertRange(1,values);return values.Count+1;", 0, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_shared_semantics(string name, string body, int allocations, int resizes, string helpers = "")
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
    [InlineData("List<int> a=new();a.InsertRange();return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.InsertRange(0);return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.InsertRange(collection:new[]{1},0);return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.InsertRange(index:0,index:new[]{1});return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.InsertRange(at:0,collection:new[]{1});return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();int[] source={1};a.InsertRange(0,ref source);return 0;", "", "SHP3015")]
    [InlineData("List<int> a=new();a.InsertRange(true,new[]{1});return 0;", "", "SHP1004")]
    [InlineData("List<int> a=new();a.InsertRange(0,new byte[]{1});return 0;", "", "SHP1004")]
    [InlineData("List<char> a=new();a.InsertRange(0,\"ab\");return 0;", "", "SHP3024")]
    [InlineData("List<Leaf> a=new();a.InsertRange(0,new[]{new Leaf()});return 0;", "", "SHP3057")]
    [InlineData("List<int> a;a.InsertRange(0,new[]{1});return 0;", "", "SHP2001")]
    [InlineData("List<int> a=new();int index;a.InsertRange(index,new[]{1});return 0;", "", "SHP2001")]
    [InlineData("List<int> a=new();int[] source;a.InsertRange(0,source);return 0;", "", "SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.InsertRange(0,new[]{1});return b.Count;", "", "OWN2001")]
    [InlineData("return 0;", "static void Bad(in List<int> a){a.InsertRange(0,new[]{1});}", "SHP3006")]
    [InlineData("List<int> a=new(1){1};ref int item=ref a[0];a.InsertRange(0,new[]{2});return item;", "", "OWN2002")]
    [InlineData("List<int> a=new(1){1};var view=CollectionsMarshal.AsSpan(a);a.InsertRange(0,view);return 0;", "", "OWN2002")]
    [InlineData("List<int> a=new();a.InsertRange(Change(ref a),new[]{1});return 0;", "static int Change(ref List<int> a){a.Clear();return 0;}", "OWN2002")]
    [InlineData("List<int> source=new(1){1};List<int> a=new();a.InsertRange(collection:source,index:Change(ref source));return 0;", "static int Change(ref List<int> source){source.Clear();return 0;}", "OWN2002")]
    [InlineData("return 0;", "static void Bad<T>(ref List<T> a,T[] source){a.InsertRange(0,source);}", "SHP3057")]
    public void Invalid_arguments_and_conflicting_borrows_are_rejected(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    private static string MatrixSource() => Source("""
        for(int length=0;length<=6;length++)
            for(int index=0;index<=length;index++)
                for(int reserve=0;reserve<2;reserve++)
                    if(!Self(length,index,reserve!=0))return 1;
        for(int length=0;length<=4;length++)
            for(int incoming=0;incoming<=4;incoming++)
                for(int index=0;index<=length;index++)
                    for(int reserve=0;reserve<2;reserve++)
                        if(!External(length,incoming,index,reserve!=0))return 2;
        return 7;
        """, """
        static bool Self(int length,int index,bool reserve){
            List<int> values=new(reserve?length*2:length);
            for(int i=0;i<length;i++)values.Add(i+10);
            values.InsertRange(collection:(values),index:index);
            if(values.Count!=length*2||values.Capacity<values.Count)return false;
            for(int i=0;i<values.Count;i++){
                int original=i<index?i:i<index+length?i-index:i-length;
                if(values[i]!=original+10)return false;
            }
            return true;
        }
        static bool External(int length,int incoming,int index,bool reserve){
            List<int> values=new(reserve?length+incoming:length);
            for(int i=0;i<length;i++)values.Add(i+10);
            int[] source=new int[incoming];
            for(int i=0;i<incoming;i++)source[i]=i+100;
            values.InsertRange(index,source);
            if(values.Count!=length+incoming||values.Capacity<values.Count)return false;
            for(int i=0;i<values.Count;i++){
                int expected=i<index?i+10:i<index+incoming?i-index+100:i-incoming+10;
                if(values[i]!=expected)return false;
            }
            return true;
        }
        """);

    [Fact]
    public void Every_small_self_and_external_insertion_position_matches_csharp()
    {
        var source = MatrixSource();
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "array_reserved" or "list_growth" or "nullable" or "padded" or "index_snapshot" or "reverse_order" or "sibling_fields")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], row.Length > 4 ? (string)row[4] : ""), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_insertion_preserves_complete_values(string name, string source, bool optimize)
        => await RunNative(source, name, optimize, 7);

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_small_position_matrix(bool optimize) => await RunNative(MatrixSource(), "matrix", optimize, 7);

    [WindowsTheory]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public async Task Empty_source_still_checks_index(int index, bool optimize)
    {
        var source = Source($"List<int> values=new(1){{7}};values.InsertRange({index},new int[0]);return 0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        await RunNative(source, "invalid", optimize, 70);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Zero_size_batches_check_overflow_without_traversal(bool overflow, bool optimize)
    {
        var body = overflow
            ? "Empty[] source=new Empty[1073741824];List<Empty> values=new();values.InsertRange(0,source);values.InsertRange(1,values);return 0;"
            : "Empty[] source=new Empty[2147483646];List<Empty> values=new();values.InsertRange(0,source);values.InsertRange(1,new Empty[1]);return values.Count==2147483647&&values.Capacity==2147483647?7:0;";
        await RunNative(Source(body), "zero", optimize, overflow ? 70 : 7);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Self_insertion_reuses_capacity_or_reads_forcibly_relocated_storage(bool enough, bool optimize)
    {
        var source = Source("List<int> values=new(" + (enough ? 6 : 3) + "){1,2,3};values.InsertRange(1,values);return values.Count==6&&values[0]==1&&values[1]==1&&values[2]==2&&values[3]==3&&values[4]==2&&values[5]==3?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]));
        const string realloc = "%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)";
        Assert.Contains(realloc, ir);
        ir = ir.Replace(realloc, """
            %resized = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)
            call void @llvm.memcpy.p0.p0.i64(ptr %resized, ptr %object, i64 12, i1 false)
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
            if (kind == 0) { if (pointer == 0 || live != 0 || size != (enough ? 24UL : 12UL)) errors.Add("allocation"); live = pointer; }
            else if (kind == 3) { if (pointer != live || size != 24) errors.Add("reserve"); old = pointer; }
            else if (kind == 4) { if (pointer == 0 || pointer == old || size != 24) errors.Add("relocation"); live = pointer; }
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

    private static async Task RunNative(string source, string name, bool optimize, int expected)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
