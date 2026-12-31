using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertyPatternTests
{
    private static string Source(string body, string extra = "", string helpers = "") => """
        using System;
        using System.Collections.Generic;
        readonly record struct Point(int X,int Y);
        readonly record struct Box<T>(T Value,int Tag);
        class Leaf{
            public int Value;
            public void Deconstruct(out int value,out int tag){value=Value;tag=4;}
        }
        class Holder{public Leaf Child;public Point Position;}
        class Optional{public Leaf? Child;}
        class CopyHolder{public Mutable Value;}
        class Counter{
            public int Calls;
            public int First{get{Calls=Calls*10+1;return 3;}}
            public int Second{get{Calls=Calls*10+2;return 4;}}
            private int Hidden=>7;
            public static int Static=>7;
        }
        struct Mutable{
            public int X;public int Y;
            public int Next{get{X++;return X;}}
            public readonly int Number=>X;
        }
        struct Owned{
            public Leaf Child;
            public readonly int Number=>Child.Value;
            public int Next{get{Child.Value++;return Child.Value;}}
        }
        readonly struct Maker{public Leaf Fresh=>new(){Value=7};}
        readonly struct ViewHolder{public readonly int[] Data;public ViewHolder(int[] data){Data=data;}public ReadOnlySpan<int> View=>Data;}
        """ + extra + """
        static class Program{
            static Point Once(ref int calls){calls++;return new(3,4);}
            static int ReadCopy(in Mutable value)=>value is {Next:var x}?x+3:0;
            static int ReadOwner(in Owned value)=>value is {Number:var x}?x:0;
            static bool Output(out Leaf value){value=new(){Value=7};return true;}
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["fields", "return new Point(3,4) is {X:var x,Y:var y}?x+y:0;", 0];
        yield return ["typed", "return new Point(3,4) is Point{X:>0 and var x,Y:4}?x+4:0;", 0];
        yield return ["mixed", "return new Point(3,4) is Point(3,var y){X:var x}?x+y:0;", 0];
        yield return ["whole", "return new Point(3,4) is {X:3} whole?whole.X+whole.Y:0;", 0];
        yield return ["tuple", "return (left:3,right:4) is {left:var x,Item2:var y}?x+y:0;", 0];
        yield return ["nested", "Holder value=new(){Child=new(){Value=3},Position=new(3,4)};return value is {Child:{Value:var x},Position:(3,var y)}?x+y:0;", 2];
        yield return ["dotted", "Holder value=new(){Child=new(){Value=3},Position=new(3,4)};return value is {Child.Value:var x,Position.Y:var y}?x+y:0;", 2];
        yield return ["nullable_path", "Optional value=new(){Child=null};return value is {Child.Value:>0}?0:7;", 1];
        yield return ["nullable_path_present", "Optional value=new(){Child=new Leaf{Value=7}};return value is {Child.Value:var n}?n:0;", 2];
        yield return ["nullable_root", "Point? value=new Point(3,4);return value is {X:var x,Y:var y}?x+y:0;", 0];
        yield return ["nullable_none", "Point? value=null;return value is {X:var x}?x:7;", 0];
        yield return ["once", "int calls=0;return Once(ref calls) is {X:var x,Y:var y} && calls==1?x+y:0;", 0];
        yield return ["getter_order", "Counter value=new();bool found=value is {First:3,Second:4};return found && value.Calls==12?7:0;", 1];
        yield return ["short_circuit", "Counter value=new();bool found=value is {First:0,Second:var y};return found?0:value.Calls+6;", 1];
        yield return ["mutable", "Mutable value=new(){X=3,Y=4};return value is {Next:var x} && value.X==4?x+3:0;", 0];
        yield return ["copy_field", "CopyHolder value=new(){Value=new(){X=3,Y=4}};return value.Value is {Next:var x} && value.Value.X==3?x+3:0;", 1];
        yield return ["readonly_copy", "Mutable value=new(){X=3,Y=4};return ReadCopy(in value)==7 && value.X==3?7:0;", 0];
        yield return ["readonly_owner", "Owned value=new(){Child=new(){Value=7}};return ReadOwner(in value)==7?value.Child.Value:0;", 1];
        yield return ["fresh", "Maker value=new();return value is {Fresh:{Value:var n}}?n:0;", 1];
        yield return ["fresh_dotted", "Maker value=new();return value is {Fresh.Value:var n}?n:0;", 1];
        yield return ["generic_record", "return new Box<Point>(new(3,4),7) is {Value:{X:var x,Y:var y},Tag:7}?x+y:0;", 0];
        yield return ["outer_not", "if(new Point(3,4) is not {X:>0 and var x,Y:var y})return 0;return x+y;", 0];
        yield return ["logic", "return new Point(3,4) is {X:0} or {Y:4}?7:0;", 0];
        yield return ["array", "int[] value={1,2,3};return value is {Length:var n}?n+4:0;", 1];
        yield return ["list", "List<int> value=new(){1,2,3};return value is {Count:var n}?n+4:0;", 1];
        yield return ["span", "int[] data={1,2,3};Span<int> value=data;return value is {Length:var n}?n+4:0;", 1];
        yield return ["view_getter", "ViewHolder value=new(new int[]{1,2,3});return value is {View.Length:var n}?n+4:0;", 1];
        yield return ["switch_expression", "return new Point(3,4) switch{{X:>0 and var x,Y:var y} when x<10=>x+y,_=>0};", 0];
        yield return ["switch_statement", "switch(new Point(3,4)){default:return 0;case {X:>0 and var x,Y:var y} when x<10:return x+y;}", 0];
        yield return ["switch_owned", "Holder value=new(){Child=new(){Value=7},Position=new(3,4)};return value switch{{Child.Value:var n}=>n};", 2];
        yield return ["span_switch", "int[] data={1,2,3};Span<int> value=data;return value switch{{Length:var n}=>n+4};", 1];
        yield return ["guard_output", "return new Point(3,4) switch{{X:3} when Output(out var leaf)=>leaf.Value,_=>0};", 1];
        yield return ["empty_scalar", "return 7 is int{} number?number:0;", 0];
        yield return ["temporary_input", "return new Leaf{Value=7} is {Value:var n}?n:0;", 1];
        yield return ["span_statement", "int[] data={3,4};Span<int> value=data;switch(value){case {Length:2}:return value[0]+value[1];default:return 0;}", 1];
        yield return ["nullable_narrowing", "Point? value=new Point(3,4);return value is {X:3} and var point?point.X+point.Y:0;", 0];
        yield return ["nullable_empty", "Point? value=new Point(3,4);return value is {} and var point?point.X+point.Y:0;", 0];
        yield return ["owned_nullable", "Leaf? value=new Leaf{Value=7};return value is {Value:7}?7:0;", 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Queries_match_csharp_and_release_owners(string name, string body, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("return new Point(3,4) is {Missing:7}?7:0;", "SHP3003")]
    [InlineData("return new Counter() is {Hidden:7}?7:0;", "SHP1006")]
    [InlineData("return new Counter() is {Static:7}?7:0;", "SHP3003")]
    [InlineData("return new Point(3,4) is Counter{First:7}?7:0;", "SHP3052")]
    [InlineData("return new Point(3,4) is {X:var x,Y:var x}?7:0;", "SHP1003")]
    [InlineData("int x=0;return new Point(3,4) is {X:var x}?7:0;", "SHP1003")]
    [InlineData("if(new Point(3,4) is {X:>5 and var x,Y:4}){}return x;", "SHP2001")]
    [InlineData("return new Point(3,4) is {X:not var x}?7:0;", "SHP3020")]
    [InlineData("return new Point(3,4) is {X:var x} or {Y:7}?x:0;", "SHP3020")]
    [InlineData("Maker value=new();return value is {Fresh:var leaf}?leaf.Value:0;", "SHP3029")]
    [InlineData("ViewHolder value=new(new int[]{7});return value is {View:var view}?view[0]:0;", "SHP3029")]
    [InlineData("return new Point(3,4) switch{{X:>0}=>7};", "SHP3021")]
    [InlineData("return (3,4) switch{(var x,var y){Item1:>0}=>x+y};", "SHP3021")]
    [InlineData("switch(new Point(3,4)){case {X:>0 and var x}:default:return x;}", "SHP2001")]
    [InlineData("Holder value=new(){Child=new(){Value=7},Position=new(3,4)};int n=value switch{{Child.Value:var x}=>x};return value.Child.Value+n;", "OWN2001")]
    [InlineData("Point value;return value is {}?7:0;", "SHP2001")]
    public void Invalid_members_captures_and_coverage_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Open_templates_and_readonly_owning_receivers_are_checked()
    {
        foreach (var helper in new[]{
            "static int Read<T>(T value)=>value is {Missing:7}?7:0;",
            "static int Bad(in Owned value)=>value is {Next:7}?7:0;"})
            Assert.False(FrontendTests.Compile(Source("return 0;", helpers: helper)).Success);
    }

    [Fact]
    public void Interface_getters_are_resolved_through_open_constraints()
    {
        var source = Source("Item value=new();return Read(ref value);",
            "interface IValue{int Value{get;}} struct Item:IValue{public int Value=>7;}",
            "static int Read<T>(ref T value) where T:unmanaged,IValue=>value is {Value:var n}?n:0;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("var value=Find(7);return value is {IsSome:true,Value:{Value:var n}}?n:0;", 1)]
    [InlineData("var value=Option<Leaf>.None;return value is {IsSome:true,Value:{Value:>0}}?0:7;", 0)]
    [InlineData("var value=Option<Numbers>.Some(new(){First=3,Second=4});return value is {IsSome:true,Value:{First:var x,Second:var y}}?x+y:0;", 0)]
    [InlineData("var value=Result<int,Leaf>.Err(New(7));return value is {IsErr:true,Error:{Value:var n}}?n:0;", 1)]
    [InlineData("var value=Find(7);return value is {Value.Value:var n,IsSome:true}?n:0;", 1)]
    [InlineData("return Find(7) switch{{IsSome:true,Value:{Value:var n}}=>n,_=>0};", 1)]
    [InlineData("var value=Option<(int,int)>.Some((3,4));return value is {IsSome:true,Value:(var x,var y)}?x+y:0;", 0)]
    [InlineData("Shelf value=new(){Item=Option<Owner>.Some(Own(3)),Outcome=Result<Leaf,Leaf>.Ok(New(4))};return value is {Item:{IsSome:true,Value:{Child.Value:var x}},Outcome:{IsOk:true,Value:{Value:var y}}}?x+y:0;", 3)]
    public void Variant_payloads_can_contain_recursive_queries(string body, int allocations)
    {
        var source = VariantCases.Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Fact]
    public void Readonly_variant_payloads_keep_the_original_permissions()
    {
        var source = VariantCases.Source("var value=Find(7);return Nested(in value);",
            "static int Nested(in Option<Leaf> value)=>value is {IsSome:true,Value:{Value:var n}}?n:0;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var invalid = FrontendTests.Compile(VariantCases.Source("return 0;",
            "static int Bad(in Option<Writer> value)=>value is {IsSome:true,Value:{Next:7}}?7:0;")+
            "struct Writer{public Leaf Child;public int Next{get{Child.Value++;return Child.Value;}}}");
        Assert.False(invalid.Success);
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP3006");
    }

    [Theory]
    [InlineData("return Option<Leaf>.None is {Value:{Value:var n}}?n:0;")]
    [InlineData("return Find(7) is {IsNone:true,Value:{Value:var n}}?n:0;")]
    [InlineData("return Result<int,Leaf>.Err(New(7)) is {IsOk:true,Error:{Value:var n}}?n:0;")]
    [InlineData("return Option<int>.Some(7) is {IsSome.Missing:7}?7:0;")]
    public void Recursive_variant_payloads_require_an_explicit_matching_tag(string body)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3023");
    }

    private static string ResourceSource(bool matched) => Source("Maker value=new();bool found=(value is {Fresh.Value:"+(matched?"7":"8")+"})=="+(matched?"true":"false")+" && Check(new Leaf{Value=7});return found?7:0;",
        helpers: "static bool Check(Leaf value)=>value.Value==7;");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Owned_getter_results_are_dropped_at_both_query_exits(bool matched)
    {
        var source = ResourceSource(matched);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(new[]{"allocate:Leaf#1","drop:Leaf#1","allocate:Leaf#2","drop:Leaf#2"}, result.Events);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "mixed" or "fresh_dotted" or "span_switch" or "guard_output")
        .SelectMany(row => new[]{false,true}.Select(optimize => row.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_queries_preserve_values(string name, string body, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_variant_queries_only_read_active_payloads(bool optimize)
    {
        foreach (var input in new[]{"Find(7)","Option<Leaf>.None"})
        {
            var source = VariantCases.Source("var value="+input+";return value is {IsSome:true,Value:{Value:var n}}?n:7;");
            var compilation = FrontendTests.Compile(source);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            using var directory = new TestDirectory();
            var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"variant.exe"), optimize);
            Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_owned_getter_results_are_dropped_on_both_query_edges(bool optimize)
    {
        foreach (var matched in new[]{false,true})
        {
            var compilation = FrontendTests.Compile(ResourceSource(matched));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var reference = compilation.InterpretWithResources();
            var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]));
            using var directory = new TestDirectory();
            var objectPath = Path.Combine(directory.Path, "observed.obj");
            var libraryPath = Path.Combine(directory.Path, "observed.dll");
            NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes);
            var toolchain = NativeToolchain.Discover();
            var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,
                ["/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", $"/out:{libraryPath}", objectPath,
                    toolchain.Kernel32Path, "/export:run=sharpest_export_run", "/export:set_observer=sharpest_test_set_observer"]);
            Assert.Equal(0, link.ExitCode);
            var live = new HashSet<nint>();
            var events = new List<string>();
            var errors = new List<string>();
            Observer observer = (kind, pointer, sizeOrSuccess) =>
            {
                if (kind == 0)
                {
                    if (pointer == 0 || sizeOrSuccess != 4 || !live.Add(pointer)) errors.Add("invalid allocation");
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
                Assert.Equal(reference.Events.Select(item => item.Split(':')[0]), events);
            }
            finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong sizeOrSuccess);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
