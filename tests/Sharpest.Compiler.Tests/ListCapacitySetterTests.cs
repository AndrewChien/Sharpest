using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListCapacitySetterTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;using System.Runtime.InteropServices;class Leaf{public int Key;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, int resizes = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations, resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("allocate_exact", "List<int> values=new();values.Capacity=3;values.Add(7);return values.Capacity==3&&values.Count==1?values[0]:0;", resizes: 0);
        yield return Case("grow_and_shrink", "List<int> values=new(8){1,7};values.Capacity=2;values.Capacity=11;return values.Count==2&&values.Capacity==11&&values[0]==1?values[1]:0;", resizes: 2);
        yield return Case("same", "List<int> values=new(8){7};values.Capacity=values.Capacity;return values.Capacity==8?values[0]:0;", resizes: 0);
        yield return Case("zero_same", "List<int> values=new();values.Capacity=0;return values.Capacity==0?7:0;", 0, 0);
        yield return Case("release_and_reuse", "List<int> values=new(9);values.Capacity=0;values.Capacity=3;values.Add(7);return values.Count==1&&values.Capacity==3?values[0]:0;", 2, 0);
        yield return Case("empty_positive_shrink", "List<int> values=new(9);values.Capacity=3;return values.Count==0&&values.Capacity==3?7:0;");
        yield return Case("owned_class", "List<Leaf> values=new(3){new(){Key=1},new(){Key=7}};values.Capacity=9;values.Capacity=2;return values.Count==2&&values[0].Key==1?values[1].Key:0;", 3, 2);
        yield return Case("owned_struct", "List<Owner> values=new(9){new(){Value=new(){Key=7}}};values.Capacity=1;return values[0].Value.Key;", 2, types: "struct Owner{public Leaf Value;}");
        yield return Case("owned_string", "List<string> values=new(9){\"sharp\"};values.Capacity=1;return values[0]==\"sharp\"?7:0;");
        yield return Case("owned_array", "List<int[]> values=new(9){new int[]{1,7}};values.Capacity=1;return values[0][1];", 2);
        yield return Case("nullable", "List<bool?> values=new(9){true,null,false};values.Capacity=3;return values[1] is null&&values[2]==false?7:0;");
        yield return Case("required_delegate", "List<Reader> values=new(9){new(){Read=static()=>7}};values.Capacity=1;return values[0].Read();", types: "struct Reader{public Func<int> Read;}");
        yield return Case("zero_size", "List<Unit> values=new(9){new()};values.Capacity=1;values.Capacity=3;return values.Count==1&&values.Capacity==3?7:0;", 0, 0, types: "struct Unit{}");
        yield return Case("unconstrained_generic", "List<Leaf> values=new(9){new(){Key=7}};Set(ref values,1);return values.Capacity==1?values[0].Key:0;", 2, methods: "static void Set<T>(ref List<T> values,int capacity){values.Capacity=capacity;}");
        yield return Case("assignment_result", "List<int> values=new();int result=values.Capacity=7;return values.Count==0&&values.Capacity==result?result:0;", resizes: 0);
        yield return Case("compound_reads", "List<int> values=new(3){7};int result=values.Capacity+=values.Count+1;return result==5&&values.Capacity==5?values[0]:0;");
        yield return Case("increments", "List<int> values=new(3){7};int previous=values.Capacity++;int next=++values.Capacity;int before=values.Capacity--;int after=--values.Capacity;return previous==3&&next==5&&before==5&&after==3&&values.Capacity==3?7:0;", resizes: 4);
        yield return Case("integer_updates", "List<int> values=new(7);values.Capacity*=2;values.Capacity/=2;values.Capacity%=5;values.Capacity<<=1;values.Capacity>>=1;values.Capacity|=5;values.Capacity&=3;values.Capacity^=1;values.Capacity>>>=1;return values.Capacity==1?7:0;", resizes: 9);
        yield return Case("tuple_assignment", "List<int> values=new();int other=0;(values.Capacity,other)=(7,2);return values.Capacity==7&&other==2?7:0;", resizes: 0);
        yield return Case("field_and_partial_owner", "Shelf shelf=new(){Values=new(9){7},Other=new(){Key=1}};Leaf moved=shelf.Other;shelf.Values.Capacity=1;return moved.Key==1?shelf.Values[0]:0;", 3, types: "class Shelf{public List<int> Values;public Leaf Other;}");
        yield return Case("last_borrow_use", "List<int> values=new(9){7};ref int element=ref CollectionsMarshal.AsSpan(values)[0];int before=element;values.Capacity=1;return before==values[0]?7:0;");
        yield return Case("temporary", "Make().Capacity=3;return 7;", methods: "static List<int> Make()=>new(9){7};");
        yield return Case("fresh_temporary", "new List<int>().Capacity=2;return 7;", resizes: 0);
        yield return Case("once_and_rhs_order", "List<int> values=new(3){7};int trace=0;Once(ref values,ref trace).Capacity=Arg(ref trace,2,7);Once(ref values,ref trace).Capacity+=Arg(ref trace,4,1);return trace==1214&&values.Capacity==8?7:0;", resizes: 2, methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("rhs_snapshot", "List<int> values=new(3){7};int next=7;int stored=values.Capacity=(next=9)-2;return next==9&&stored==7&&values.Capacity==7?7:0;");
        yield return Case("user_property", "Other value=default;value.Capacity=7;return value.Capacity;", 0, 0, types: "struct Other{int capacity;public int Capacity{get=>capacity;set=>capacity=value;}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Exact_capacity_and_property_results_match_fixed_csharp(string name, string source, int allocations, int resizes)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<int> values;values.Capacity=7;return 0;", "", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;values.Capacity=7;return 0;", "", "OWN2001")]
    [InlineData("return 0;", "static void Bad(in List<int> values){values.Capacity=7;}", "SHP3006")]
    [InlineData("List<int> values=new();ref readonly List<int> read=ref values;read.Capacity=0;return 0;", "", "SHP3006")]
    [InlineData("List<int> values=new(3){7};ref int element=ref CollectionsMarshal.AsSpan(values)[0];values.Capacity=3;return element;", "", "OWN2002")]
    [InlineData("List<int> values=new(3){7};Span<int> view=CollectionsMarshal.AsSpan(values);values.Capacity=7;return view[0];", "", "OWN2002")]
    [InlineData("List<int> values=new(3){7};values.Capacity=Change(ref values);return 0;", "static int Change(ref List<int> values){values.Clear();return 7;}", "OWN2002")]
    [InlineData("List<int> values=new(3){7};values.Capacity+=Consume(values);return 0;", "static int Consume(List<int> values)=>0;", "OWN2002")]
    [InlineData("List<int> values=new();values.Capacity=true;return 0;", "", "SHP1004")]
    [InlineData("List<int> values=new();long size=7;values.Capacity=size;return 0;", "", "SHP1004")]
    public void Invalid_states_values_and_relocation_conflicts_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory] [InlineData(-1)] [InlineData(int.MinValue)] [InlineData(0)] [InlineData(1)]
    public void Capacity_cannot_discard_the_live_prefix(int capacity)
    {
        var source = Source($"List<int> values=new(9){{1,7}};values.Capacity={capacity};return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("容量不能小于 Count", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void Unused_generic_setters_are_checked_without_emitting_open_accessors()
    {
        var valid = FrontendTests.Compile(Source("return 7;", "static void Set<T>(ref List<T> values){values.Capacity=values.Count;}"));
        Assert.True(valid.Success, string.Join("\n", valid.Diagnostics));
        Assert.Equal(7, valid.Interpret());
        Assert.NotEmpty(valid.EmitLlvm());
        var invalid = FrontendTests.Compile(Source("return 0;", "static void Set<T>(in List<T> values){values.Capacity=values.Count;}"));
        Assert.False(invalid.Success);
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP3006");
    }

    [Fact]
    public void Reallocation_reuses_the_owned_prefix_and_requests_exact_bytes()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(8){1,7};values.Capacity=3;values.Capacity=11;values.Clear();values.Capacity=0;return 7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        Assert.Equal(2, result.ReallocationCount);
        Assert.Equal(32, result.TotalAllocatedPayloadBytes);
        Assert.Equal(56, result.TotalReallocatedPayloadBytes);
    }

    [WindowsTheory] [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public async Task Native_capacity_preserves_owners_and_property_results(bool optimize, bool invalid)
    {
        var source = Source(invalid ? "List<Unit> units=new(3){new(),new()};units.Capacity=1;return 1;" : """
            List<Leaf> values=new(3){new(){Key=1},new(){Key=7}};Set(ref values,7);values.Capacity=2;
            if(values[0].Key!=1||values[1].Key!=7||values.Capacity!=2)return 1;
            int previous=values.Capacity++;int next=++values.Capacity;if(previous!=2||next!=4||values.Count!=2)return 2;
            (values.Capacity,next)=(7,9);if(values.Capacity!=7||next!=9)return 3;
            values.Clear();values.Capacity=0;values.Capacity=1;values.Add(new(){Key=7});
            List<Reader> readers=new(9){new(){Read=static()=>7}};readers.Capacity=1;if(readers[0].Read()!=7)return 4;
            List<bool?> flags=new(9){true,null,false};flags.Capacity=3;if(flags[1] is not null||flags[2].Value)return 5;
            List<Unit> units=new();units.Capacity=int.MaxValue;units.Add(new());units.Add(new());units.Capacity=2;
            if(units.Count!=2||units.Capacity!=2)return 6;units.Clear();units.Capacity=0;return values[0].Key;
            """, "static void Set<T>(ref List<T> values,int capacity){values.Capacity=capacity;}", "struct Unit{}struct Reader{public Func<int> Read;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "capacity.exe"), optimize);
        Assert.Equal(invalid ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_reallocation_installs_the_new_address_or_terminates(bool failure)
    {
        var source = Source("List<Leaf> values=new(3){new(){Key=1},new(){Key=7}};values.Capacity=7;values.Capacity=2;return values.Capacity==2&&values[0].Key==1?values[1].Key:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        const string realloc = "%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)";
        Assert.Contains(realloc, ir);
        // Both resizes keep exactly two live class handles (16 bytes).
        ir = ir.Replace(realloc, failure ? "%resized = inttoptr i64 0 to ptr" : """
            %resized = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)
            call void @llvm.memcpy.p0.p0.i64(ptr %resized, ptr %object, i64 16, i1 false)
            store i64 0, ptr %object
            %released_old = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)
            """).Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("ptr allocptr %object", "ptr %object");
        if (!ir.Contains("declare void @llvm.memcpy.p0.p0.i64(")) ir += "\ndeclare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)\n";
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "capacity.obj");
        var executable = Path.Combine(directory.Path, "capacity.exe");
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
