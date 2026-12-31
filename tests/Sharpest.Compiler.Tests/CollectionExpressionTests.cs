using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CollectionExpressionTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        readonly record struct Point(int X,int Y);
        struct Empty{}
        class Leaf{public int Value;}
        class Bucket{public int[] Items=[3,4];}
        static class Program{
            static int Read(int[] value)=>value[0]+value[1];
            static int ReadView(ReadOnlySpan<int> value)=>value[0]+value[1];
            static int Mark(ref int trace,int digit,int value){trace=trace*10+digit;return value;}
            static int[] Items(ref int trace){trace=trace*10+2;return new[]{3,4};}
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array", "int[] value=[3,4];return value[0]+value[1];", 1];
        yield return ["list", "List<int> value=[3,4];return value[0]+value[1];", 1];
        yield return ["span", "Span<int> value=[3,4];value[0]=4;return value[0]+value[1]-1;", 0];
        yield return ["readonly_span", "ReadOnlySpan<int> value=[3,4];return value[0]+value[1];", 0];
        yield return ["empty_array", "int[] value=[];return value.Length+7;", 0];
        yield return ["empty_list", "List<int> value=[];return value.Count+7;", 0];
        yield return ["empty_span", "Span<int> value=[];return value.Length+7;", 0];
        yield return ["empty_readonly", "ReadOnlySpan<int> value=[];return value.Length+7;", 0];
        yield return ["byte", "byte[] value=[3,4,];return value[0]+value[1];", 1];
        yield return ["bool", "List<bool> value=[true,false];return value[0]&&!value[1]?7:0;", 1];
        yield return ["record", "Point[] value=[new(3,4)];return value[0].X+value[0].Y;", 1];
        yield return ["owned_array", "Leaf first=new(){Value=3};Leaf[] value=[first,new(){Value=4}];return value[0].Value+value[1].Value;", 3];
        yield return ["owned_list", "Leaf first=new(){Value=3};List<Leaf> value=[first,new(){Value=4}];return value[0].Value+value[1].Value;", 3];
        yield return ["return", "return Read(Build());", 1, "static int[] Build()=>[3,4];"];
        yield return ["argument", "return Read([3,4]);", 1];
        yield return ["view_argument", "return ReadView([3,4]);", 0];
        yield return ["cast", "var value=(int[])[3,4];return value[0]+value[1];", 1];
        yield return ["nullable", "int[]? value=[3,4];return value is [var x,var y]?x+y:0;", 1];
        yield return ["condition", "bool choose=false;int[] value=choose?[1,2]:[3,4];return value[0]+value[1];", 1];
        yield return ["assignment", "int[] value=[1];value=[3,4];return value[0]+value[1];", 2];
        yield return ["member_initializer", "Bucket value=new();return value.Items[0]+value.Items[1];", 2];
        yield return ["generic_owned", "Leaf[] value=Pack(new Leaf{Value=3},new Leaf{Value=4});return value[0].Value+value[1].Value;", 3,
            "static T[] Pack<T>(T first,T second)=>[first,second];"];
        yield return ["array_spread", "int[] source={3,4};int[] value=[..source];source[0]=5;return value[0]+value[1];", 2];
        yield return ["list_spread", "List<int> source=new(2){3,4};List<int> value=[..source];source.Clear();return value[0]+value[1];", 2];
        yield return ["mixed_spreads", "int[] a={1,3};List<int> b=new(1){4};int[] value=[0,..a,..b,9];return value.Length==5?value[2]+value[3]:0;", 3];
        yield return ["span_spread", "Span<int> source=stackalloc int[]{3,4};Span<int> value=[1,..source,9];value[1]=5;return source[0]+value[2];", 0];
        yield return ["readonly_spread", "int[] source={3,4};ReadOnlySpan<int> value=[..source];source[0]=5;return value[0]+value[1];", 1];
        yield return ["empty_spread", "int[] source={};int[] value=[..source];return value.Length+7;", 0];
        yield return ["empty_list_spread", "List<int> source=new();List<int> value=[..source];return value.Count+7;", 0];
        yield return ["empty_span_spread", "ReadOnlySpan<int> source=ReadOnlySpan<int>.Empty;Span<int> value=[..source];return value.Length+7;", 0];
        yield return ["empty_prefix", "int[] source={};int[] value=[3,..source,4];return value[0]+value[1];", 1];
        yield return ["widen_byte", "byte[] source={3,4};int[] value=[..source];return value[0]+value[1];", 2];
        yield return ["widen_char", "ReadOnlySpan<char> source=stackalloc char[]{'3','4'};Span<int> value=[..source];return value[0]+value[1]-96;", 0];
        yield return ["spread_record", "Point[] source={new(3,4)};List<Point> value=[..source];return value[0].X+value[0].Y;", 2];
        yield return ["temporary_spread", "int trace=0;int[] value=[Mark(ref trace,1,0),..Items(ref trace),Mark(ref trace,3,9)];return trace==123?value[1]+value[2]:0;", 2];
        yield return ["value_snapshots", "int n=3;int[] source={4};int[] value=[n,..source,(n=8)];return value[2]==8?value[0]+value[1]:0;", 2];
        yield return ["cast_spread", "int[] value=[..(int[])[3,4]];return value[0]+value[1];", 2];
        yield return ["generic_spread", "int[] source={3,4};int[] value=Copy(source);return value[0]+value[1];", 2,
            "static T[] Copy<T>(T[] source) where T:unmanaged=>[..source];"];
        yield return ["loop_reentry", "int sum=0;for(int i=0;i<2;i++){Span<int> source=stackalloc int[]{i,3};Span<int> value=[..source];sum+=value[0]+value[1];}return sum;", 0];
        yield return ["nested_source", "Bucket source=new();int[] value=[..source.Items];return value[0]+value[1];", 3];
        yield return ["readonly_input", "int[] source={3,4};return Read(Copy(in source));", 2,
            "static int[] Copy(in int[] source)=>[..source];"];
        yield return ["empty_return", "return Empty().Length+7;", 0, "static ReadOnlySpan<int> Empty()=>[];"];
        yield return ["repeat_source", "int[] source={3,4};int[] value=[..source,..source];return value.Length==4?value[0]+value[3]:0;", 2];
        yield return ["replace_source", "int[] value={3,4};value=[..value];return value[0]+value[1];", 2];
        yield return ["replace_list", "List<int> value=new(2){3,4};value=[..value];return value[0]+value[1];", 2];
        yield return ["read_source", "Span<int> source=stackalloc int[]{3,4};int[] value=[..source,source[0]];return value[0]+value[1];", 1];
        yield return ["span_record", "Point[] source={new(3,4)};Span<Point> value=[..source];return value[0].X+value[0].Y;", 1];
        yield return ["static_empty_source", "int[] value=[..ReadOnlySpan<int>.Empty,3,4];return value[0]+value[1];", 1];
        yield return ["string_owners", "string left=\"a\",right=\"b\";string[] value=[left+right,right+left];return value[0]==\"ab\"&&value[1]==\"ba\"?7:0;", 3];
        yield return ["zero_sized", "Empty[] source={new(),new()};List<Empty> value=[new(),..source];return value.Count+source.Length+2;", 0];
        yield return ["output_scope", "int[] value=[Seed(out var n),..new[]{n},n];return value[0]+value[1]+value[2]==21?7:0;", 2,
            "static int Seed(out int value){value=7;return value;}"];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Collections_match_csharp_values_and_independent_resource_counts(string name, string body, int allocations, string helpers = "")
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
        Assert.Equal(0, result.ReallocationCount);
    }

    [Theory]
    [InlineData("var value=[1,2];return 0;", "SHP3056")]
    [InlineData("int value=[];return value;", "SHP3056")]
    [InlineData("int[] value=[true];return 0;", "SHP1004")]
    [InlineData("int[] value=[..7];return 0;", "SHP3056")]
    [InlineData("byte[] value=[..new int[]{3,4}];return 0;", "SHP1004")]
    [InlineData("char[] value=[..new byte[]{3,4}];return 0;", "SHP1004")]
    [InlineData("int[] value=[..\"ab\"];return 0;", "SHP3024")]
    [InlineData("Leaf[] source={new(){Value=7}};Leaf[] value=[..source];return 0;", "SHP3056")]
    [InlineData("Span<Leaf> value=[new(){Value=7}];return 0;", "SHP3056")]
    [InlineData("Leaf first=new(){Value=7};Leaf[] value=[first,first];return 0;", "OWN2001")]
    [InlineData("int x;int[] value=[x];return 0;", "SHP2001")]
    [InlineData("int[] source;int[] value=[..source];return 0;", "SHP2001")]
    [InlineData("int[] source={3,4};int[] value=[..source,(source[0]=7)];return 0;", "OWN2002")]
    [InlineData("List<int> source=new(1){7};int[] value=[..source,Mutate(ref source)];return 0;", "OWN2002")]
    [InlineData("ReadOnlySpan<int> value=[3,4];value[0]=5;return 0;", "SHP3006")]
    public void Invalid_targets_elements_and_conflicting_spreads_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "static int Mutate(ref List<int> value){value.Clear();return 0;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Spread_templates_and_new_stack_storage_keep_return_checks()
    {
        var template = FrontendTests.Compile(Source("return 0;", "static T[] Bad<T>(T[] source)=>[..source];"));
        Assert.Contains(template.Diagnostics, diagnostic => diagnostic.Code == "SHP3056");
        foreach (var expression in new[] { "[source[0],4]", "[..source]" })
        {
            var compilation = FrontendTests.Compile(Source("return 0;", "static ReadOnlySpan<int> Bad(ReadOnlySpan<int> source)=>" + expression + ";"));
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
        }
    }

    [Fact]
    public void List_collection_capacity_is_exact_and_distinct_from_constructor_initializers()
    {
        var compilation = FrontendTests.Compile(Source("int[] source={2,3};List<int> value=[1,..source,4,5];return value.Count*10+value.Capacity;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(55, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(0, result.ReallocationCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "mixed_spreads" or "span_spread" or "widen_char" or "temporary_spread" or "owned_array" or "loop_reentry")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], row.Length > 3 ? (string)row[3] : ""), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_collections_preserve_values(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData("Empty[]", false)]
    [InlineData("Empty[]", true)]
    [InlineData("List<Empty>", false)]
    [InlineData("List<Empty>", true)]
    [InlineData("Span<Empty>", false)]
    [InlineData("Span<Empty>", true)]
    public async Task Length_overflow_panics_before_allocation_or_copy(string target, bool optimize)
    {
        // Zero-sized native elements represent this legal source length without
        // allocating gigabytes or traversing it before the checked addition.
        var collection = target == "Empty[]" ? "[..source,..source]" : "[new(),..source]";
        var length = target == "Empty[]" ? "1073741824" : "2147483647";
        var compilation = FrontendTests.Compile(Source("Empty[] source=new Empty[" + length + "];" + target + " value=" + collection + ";return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "overflow.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_spreads_allocate_only_the_exact_array_and_list_buffers(bool optimize)
    {
        var source = Source("ReadOnlySpan<int> source=stackalloc int[]{3,4};int[] array=[0,..source,9];List<int> list=[..source];Span<int> stack=[1,..source,2];return array[1]+list[1]+stack[0]-1;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var reference = compilation.InterpretWithResources();
        Assert.Equal(7, reference.ExitCode);
        Assert.Equal(new[] { "allocate:int[]#1", "allocate:List<int>#2", "drop:List<int>#2", "drop:int[]#1" }, reference.Events);
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]));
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
        var live = new HashSet<nint>();
        var allocations = new List<ulong>();
        var events = new List<string>();
        var errors = new List<string>();
        Observer observer = (kind, pointer, sizeOrSuccess) =>
        {
            if (kind == 0)
            {
                if (pointer == 0 || !live.Add(pointer)) errors.Add("invalid allocation");
                allocations.Add(sizeOrSuccess);
                events.Add("allocate");
            }
            else
            {
                if (sizeOrSuccess == 0 || !live.Remove(pointer)) errors.Add("invalid free");
                events.Add("drop");
            }
        };
        var handle = NativeLibrary.Load(libraryPath);
        try
        {
            Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))());
            Assert.Empty(errors);
            Assert.Empty(live);
            Assert.Equal(new ulong[] { 16, 8 }, allocations);
            Assert.Equal(reference.Events.Select(item => item.Split(':')[0]), events);
        }
        finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong sizeOrSuccess);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
