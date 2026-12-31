using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListPatternTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        readonly record struct Point(int X,int Y);
        class Leaf{public int Value;}
        class Holder{public int[] Items;}
        class Auto{public int Length{get;set;}public int this[int index]=>index+3;}
        readonly struct NoIndexer{public int Length=>0;}
        class Trace{
            public int Calls;
            public int Length{get{Calls=Calls*10+1;return 3;}}
            public int this[int index]{get{Calls=Calls*10+index+2;return index==0?3:index==2?4:0;}}
        }
        readonly struct Counted{public int Count=>2;public int this[int index]=>index+3;}
        struct Mutable{public int Reads;public int Length{get{Reads++;return 2;}}public readonly int this[int index]=>index+3;}
        readonly struct Fresh{public int Length=>2;public Leaf this[int index]=>new(){Value=index+3};}
        class Sliced{
            public int Calls;
            public int Length=>3;
            public int this[int index]=>index==0?1:4;
            public int[] Slice(int start,int length){Calls++;return new[]{7};}
        }
        interface IItems{int Length{get;}int this[int index]{get;}}
        struct Numbers:IItems{public int Length=>2;public int this[int index]=>index+3;}
        static class Program{
            static int[] Once(ref int calls){calls++;return new[]{3,4};}
            static int Read(in Mutable value)=>value is [var x,var y]?x+y:0;
            static int Borrow(in int[] value)=>value is [..var copy]?copy[0]+copy[1]:0;
            static int Generic<T>(T value) where T:unmanaged,IItems=>value is [var x,var y]?x+y:0;
            static int Take(int[] value)=>value[0];
        """+helpers+"public static int Main(){"+body+"}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array", "int[] value={3,4};return value is [var x,var y]?x+y:0;", 1];
        yield return ["empty", "int[] value={};return value is []?7:0;", 0];
        yield return ["empty_mismatch", "int[] value={3};return value is []?0:7;", 1];
        yield return ["too_short", "int[] value={};return value is [var x,..,var y]?x+y:7;", 0];
        yield return ["prefix_suffix", "int[] value={3,8,9,4};return value is [var x,..,var y]?x+y:0;", 1];
        yield return ["slice_empty", "int[] value={3,4};return value is [var x,..,var y]?x+y:0;", 1];
        yield return ["slice_only", "int[] value={};bool found=value is [..];return found?7:0;", 0];
        yield return ["scalar_patterns", "byte[] value={3,4};return value is [>0 and var x,4]?x+4:0;", 1];
        yield return ["logical", "int[] value={3,4};return value is [0,..] or [3,4]?7:0;", 1];
        yield return ["outer_not", "int[] value={3,4};if(value is not [>0 and var x,var y])return 0;return x+y;", 1];
        yield return ["input_once", "int calls=0;return Once(ref calls) is [var x,var y] && calls==1?x+y:0;", 1];
        yield return ["list", "List<int> value=new(2){3,4};return value is [var x,var y]?x+y:0;", 1];
        yield return ["span", "int[] data={3,4};Span<int> value=data;return value is [var x,var y]?x+y:0;", 1];
        yield return ["readonly_span", "int[] data={3,4};ReadOnlySpan<int> value=data;return value is [var x,var y]?x+y:0;", 1];
        yield return ["stack", "Span<int> value=stackalloc int[]{3,4};return value is [var x,var y]?x+y:0;", 0];
        yield return ["property", "Holder value=new(){Items=new[]{3,4}};return value is {Items:[var x,var y]}?x+y:0;", 2];
        yield return ["positional", "return (new[]{3,4},7) is ([var x,var y],7)?x+y:0;", 1];
        yield return ["element_property", "Point[] value={new(3,4)};return value is [{X:var x,Y:var y}]?x+y:0;", 1];
        yield return ["nested", "List<Holder> value=new(1){new(){Items=new[]{3,4}}};return value is [{Items:[var x,var y]}]?x+y:0;", 3];
        yield return ["owning_elements", "Leaf[] value={new(){Value=3},new(){Value=4}};bool found=value is [{Value:3},..,{Value:4}];return found?value[0].Value+value[1].Value:0;", 3];
        yield return ["array_slice", "int[] value={1,3,4,9};return value is [1,..var middle,9]?middle[0]+middle[1]:0;", 2];
        yield return ["slice_independent", "int[] value={1,7,4};if(value is [1,..var middle,4]){value[1]=8;return middle[0];}return 0;", 2];
        yield return ["nested_slice", "int[] value={1,3,4,9};return value is [1,..[var x,var y],9]?x+y:0;", 2];
        yield return ["span_slice", "int[] data={1,3,4,9};Span<int> value=data;return value is [1,..[var x,var y],9]?x+y:0;", 1];
        yield return ["list_slice", "List<int> value=new(4){1,3,4,9};return value is [1,..var middle,9]?middle[0]+middle[1]:0;", 2];
        yield return ["span_slice_property", "int[] data={1,3,4,9};ReadOnlySpan<int> value=data;return value is [1,..{Length:2},9]?7:0;", 1];
        yield return ["custom_count", "Counted value=new();return value is [var x,var y]?x+y:0;", 0];
        yield return ["custom_order", "Trace value=new();bool found=value is [3,..,4];return found && value.Calls==124?7:0;", 1];
        yield return ["discard", "Trace value=new();bool found=value is [_,..,_];return found && value.Calls==1?7:0;", 1];
        yield return ["short_circuit", "Trace value=new();bool found=value is [8,..,var last];return found?0:value.Calls-5;", 1];
        yield return ["custom_slice", "Sliced value=new();return value is [1,..var middle,4] && value.Calls==1?middle[0]:0;", 2];
        yield return ["mutable", "Mutable value=new();return value is [var x,var y] && value.Reads==1?x+y:0;", 0];
        yield return ["readonly_copy", "Mutable value=new();return Read(in value)==7 && value.Reads==0?7:0;", 0];
        yield return ["generic", "return Generic(new Numbers());", 0];
        yield return ["getter_owned", "Fresh value=new();return value is [{Value:var x},{Value:var y}]?x+y:0;", 2];
        yield return ["switch_expression", "int[] value={3,4};return value switch{[]=>0,[var x,var y]=>x+y,_=>0};", 1];
        yield return ["switch_statement", "int[] value={3,4};switch(value){case [var x,var y] when x>0:return x+y;default:return 0;}", 1];
        yield return ["length_coverage", "int[] value={7};return value switch{[]=>0,[var x,..]=>x};", 1];
        yield return ["slice_coverage", "int[] value={3,4};return value switch{[]=>0,[..var copy]=>copy[0]+copy[1]};", 2];
        yield return ["nullable", "int[]? value=new[]{3,4};return value is [var x,var y]?x+y:0;", 1];
        yield return ["nullable_none", "int[]? value=null;return value is [var x,var y]?0:7;", 0];
        yield return ["empty_slice_result", "int[] value={};return value is [..var copy] && copy.Length==0?7:0;", 0];
        yield return ["empty_list_slice", "List<int> value=new(2){3,4};return value is [3,..var copy,4] && copy.Count==0?7:0;", 1];
        yield return ["typed_slice", "int[] value={3,4};return value is [..int[] copy]?copy[0]+copy[1]:0;", 2];
        yield return ["slice_whole", "int[] value={3,4};return value is [..[3,4] copy]?copy[0]+copy[1]:0;", 2];
        yield return ["readonly_source", "int[] value={3,4};return Borrow(in value);", 2];
        yield return ["nullable_narrowing", "int[]? value=new[]{3,4};return value is [_,_] and {Length:2}?7:0;", 1];
        yield return ["auto_length", "Auto value=new(){Length=2};return value is [var x,var y]?x+y:0;", 1];
        yield return ["nullable_switch", "int[]? value=new[]{7};return value switch{null=>0,[]=>0,[var x,..]=>x};", 1];
        yield return ["nested_view", "List<Holder> value=new(1){new(){Items=new[]{3,4}}};Span<int> view=value[0].Items;view[0]=4;return value is [{Items:[4,var y]}]?y+3:0;", 3];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void List_queries_match_csharp_and_release_resources(string name,string body,int allocations)
    {
        _=name;
        var source=Source(body);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [Theory]
    [InlineData("return 7 is [7]?7:0;","SHP3055")]
    [InlineData("int[] value={3,4};return value is [..,..]?7:0;","SHP3055")]
    [InlineData("int[] value={3,4};return value is [var x,var x]?7:0;","SHP1003")]
    [InlineData("int[] value={3,4};if(value is [0,var x]){}return x;","SHP2001")]
    [InlineData("int[] value={3,4};return value is [not var x,_]?7:0;","SHP3020")]
    [InlineData("int[] value={3,4};return value is [var x,_] or [_,4]?x:0;","SHP3020")]
    [InlineData("int[] value={3,4};return value is [_,_] all?all[0]:0;","SHP3029")]
    [InlineData("Leaf[] value={new(){Value=7}};return value is [var leaf]?leaf.Value:0;","SHP3029")]
    [InlineData("Leaf[] value={new(){Value=7}};return value is [..var copy]?7:0;","SHP3055")]
    [InlineData("Span<int> value=stackalloc int[]{3,4};return value is [..var rest]?rest[0]:0;","SHP3029")]
    [InlineData("int[] value={3,4};return value switch{[3,4]=>7};","SHP3021")]
    [InlineData("int[] value={3,4};return value switch{[..]=>7,[]=>0};","SHP3022")]
    [InlineData("int[] value={3,4};int result=value switch{[..]=>7};return value[0]+result;","OWN2001")]
    [InlineData("int[] value;return value is [..]?7:0;","SHP2001")]
    [InlineData("int[] value={7};if(value is [0,..var copy]){}return copy[0];","SHP2001")]
    [InlineData("return \"ab\" is ['a','b']?7:0;","SHP3024")]
    [InlineData("NoIndexer value=new();return value is []?7:0;","SHP3055")]
    [InlineData("List<Holder> value=new(1){new(){Items=new[]{7}}};Span<int> view=value[0].Items;value.Clear();return view[0];","OWN2002")]
    [InlineData("List<Holder> value=new(1){new(){Items=new[]{7}}};int[] moved=value[0].Items;return moved[0];","SHP3014")]
    public void Invalid_shapes_captures_and_sources_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Fact]
    public void Unused_generic_list_templates_are_checked()
    {
        var compilation=FrontendTests.Compile(Source("return 0;","static int Bad<T>(T value)=>value is [var x]?7:0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3055");
    }

    [Fact]
    public void Nonnull_sequence_lengths_cover_all_statement_entrances()
    {
        var compilation=FrontendTests.Compile(Source("int[] value={7};int result;switch(value){case []:result=0;break;case [var x,..]:result=x;break;}return result;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    [Theory]
    [InlineData("var value=Option<Numbers>.Some(new Numbers());return value is {IsSome:true,Value:[var x,var y]}?x+y:0;")]
    [InlineData("var value=Option<Numbers>.None;return value is {IsSome:true,Value:[var x,var y]}?0:7;")]
    public void Variant_payload_lists_check_the_active_tag(string body)
    {
        var source="""
            using Sharpest;
            readonly struct Numbers{public int Length=>2;public int this[int index]=>index+3;}
            static class Program{public static int Main(){
            """+body+"}}";
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source,VariantPatternCases.Adapter));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    private static string ResourceSource(bool matched)=>Source("int[] source={1,7,4};bool found=source is [1,..var copy,"+(matched?"4":"9")+"] && Take(copy)==7;Leaf next=new(){Value=7};return found=="+(matched?"true":"false")+"?next.Value:0;");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Slice_owners_are_released_after_later_failure_or_explicit_consumption(bool matched)
    {
        var source=ResourceSource(matched);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(new[]{"allocate:int[]#1","allocate:int[]#2","drop:int[]#2","allocate:Leaf#3","drop:Leaf#3","drop:int[]#1"},result.Events);
    }

    public static IEnumerable<object[]> Native()=>Values()
        .Where(row=>(string)row[0] is "array_slice" or "list_slice" or "span_slice" or "custom_slice" or "getter_owned" or "length_coverage" or "nested_view")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>row.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_list_queries_preserve_values(string name,string body,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_slice_owners_are_released_on_both_query_edges(bool optimize)
    {
        foreach(var matched in new[]{false,true})
        {
            var compilation=FrontendTests.Compile(ResourceSource(matched));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var reference=compilation.InterpretWithResources();
            var ir=OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run",compilation.Hir!.EntryPoint!.FullName)]));
            using var directory=new TestDirectory();
            var objectPath=Path.Combine(directory.Path,"observed.obj");
            var libraryPath=Path.Combine(directory.Path,"observed.dll");
            NativeLlvm.EmitObject(ir,objectPath,optimize,compilation.Lir!.LayoutTypes);
            var toolchain=NativeToolchain.Discover();
            var startup=NativeCpuStartup.Emit(objectPath,library:true,optimize);
            var arguments=new List<string>{"/nologo","/machine:x64","/dll",startup is null?"/noentry":"/entry:sharpest_dll_entry","/nodefaultlib",$"/out:{libraryPath}",objectPath,
                toolchain.Kernel32Path,toolchain.ResolveRuntimeLibrary(),toolchain.ResolveMemoryLibrary(),"/export:run=sharpest_export_run","/export:set_observer=sharpest_test_set_observer"};
            if(startup is not null)arguments.Add(startup);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,arguments);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var live=new HashSet<nint>();
            var events=new List<string>();
            var errors=new List<string>();
            Observer observer=(kind,pointer,sizeOrSuccess)=>
            {
                if(kind==0)
                {
                    if(pointer==0 || sizeOrSuccess is not (4 or 12) || !live.Add(pointer))errors.Add("invalid allocation");
                    events.Add("allocate");
                }
                else
                {
                    if(sizeOrSuccess==0 || !live.Remove(pointer))errors.Add("invalid free");
                    events.Add("drop");
                }
            };
            var handle=NativeLibrary.Load(libraryPath);
            try
            {
                Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle,"set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
                Assert.Equal(7,Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle,"run"))());
                Assert.Empty(errors);
                Assert.Empty(live);
                Assert.Equal(reference.Events.Select(item=>item.Split(':')[0]),events);
            }
            finally{NativeLibrary.Free(handle);GC.KeepAlive(observer);}
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind,nint pointer,ulong sizeOrSuccess);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
