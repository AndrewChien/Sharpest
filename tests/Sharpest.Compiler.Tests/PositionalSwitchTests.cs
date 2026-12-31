using Sharpest.Compiler;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PositionalSwitchTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        readonly record struct Point(int X,int Y);
        readonly record struct Box<T>(T Value,int Tag);
        interface IParts{void Deconstruct(out int x,out int y);}
        struct Mutable:IParts{
            public int X;public int Y;
            public void Deconstruct(out int x,out int y){x=X;y=Y;X++;}
        }
        class Leaf{public int Value;public void Deconstruct(out int x,out int y){x=Value;y=4;}}
        class Factory{
            public void Deconstruct(out Leaf left,out Leaf right){left=new(){Value=3};right=new(){Value=4};}
        }
        static class Program{
            static (int,int) Next(ref int calls){calls++;return (3,4);}
            static bool Mark(ref int calls,int digit){calls=calls*10+digit;return digit==2;}
            static bool Make(out Leaf value,bool answer){value=new(){Value=7};return answer;}
            static int Read<T>(T value) where T:unmanaged,IParts=>value switch{(var x,var y)=>x+y};
            static int Combine(Leaf first,Leaf second,int code)=>first.Value+second.Value+code;
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["expression", "return (3,4) switch{(var x,var y)=>x+y};", 0];
        yield return ["statement", "switch((3,4)){case(var x,var y):return x+y;}", 0];
        yield return ["record", "return new Point(3,4) switch{Point(>0 and var x,var y)=>x+y,_=>0};", 0];
        yield return ["nested", "switch((new Point(3,4),7)){case((var x,var y),7):return x+y;default:return 0;}", 0];
        yield return ["named", "var value=(left:3,right:4);return value switch{(left:var x,right:var y)=>x+y};", 0];
        yield return ["whole", "return (3,4) switch{(var x,var y) whole=>whole.Item1+y};", 0];
        yield return ["bool_coverage", "var value=(true,7);return value switch{(true,var n)=>n,(false,var n)=>n};", 0];
        yield return ["range_coverage", "int result;switch((3,4)){case(<0,_):result=0;break;case(>=0,var n):result=n+3;break;}return result;", 0];
        yield return ["cartesian_coverage", "var value=(true,false,7);return value switch{(true,true,_)=>0,(true,false,var n)=>n,(false,_,_)=>0};", 0];
        yield return ["not_coverage", "return (3,4) switch{not(0,_)=>7,(0,_)=>0};", 0];
        yield return ["or_pattern", "return (3,4) switch{(0,4) or (3,4)=>7,_=>0};", 0];
        yield return ["once", "int calls=0;int result=Next(ref calls) switch{(0,_)=>0,(var x,var y)=>x+y};return calls==1?result:0;", 0];
        yield return ["guard_order", "int calls=0;switch((3,4)){case(var x,var y) when Mark(ref calls,1):return 0;case(var x,var y) when Mark(ref calls,2):return calls==12?x+y:0;default:return 0;}", 0];
        yield return ["guard_copy", "var value=(3,4);return value switch{(var x,var y) when ++x<0=>0,(var x,var y)=>x+y};", 0];
        yield return ["guard_is", "return (3,4) switch{(var x,var y) when x is >0 and var n=>n+y,_=>0};", 0];
        yield return ["guard_output", "return (3,4) switch{(var x,var y) when Make(out var value,true)=>value.Value,_=>0};", 1];
        yield return ["failed_guard_output", "switch((3,4)){case(3,4) when Make(out var value,false):return 0;case(var x,var y):return x+y;}", 1];
        yield return ["grouped", "switch((3,4)){case(0,4):case(3,4):return 7;default:return 0;}", 0];
        yield return ["default_first", "switch((3,4)){default:return 0;case(3,4):return 7;}", 0];
        yield return ["goto_default", "switch((3,4)){case(3,4):goto default;default:return 7;}", 0];
        yield return ["goto_nullable", "(int,int)? value=(3,4);switch(value){case(var x,var y):goto case null;case null:return 7;}", 0];
        yield return ["nullable", "(int,int)? value=(3,4);return value switch{(var x,var y)=>x+y,null=>7};", 0];
        yield return ["nullable_none", "(int,int)? value=null;return value switch{(var x,var y)=>x+y,null=>7};", 0];
        yield return ["same_names", "switch((3,4)){case(var x,var y) when false:return 0;case(var x,var y):return x+y;}", 0];
        yield return ["nested_switch", "return (3,4) switch{(var x,var y)=>(true,x+y) switch{(true,var n)=>n,(false,_)=>0}};", 0];
        yield return ["string_leaf", "return (\"A\",7) switch{(\"A\",var n)=>n,_=>0};", 0];
        yield return ["owned_input", "return (new Leaf{Value=3},4) switch{((var x,4),var y)=>x+y,_=>0};", 1];
        yield return ["owned_outputs", "return new Factory() switch{((var x,4),(var y,4))=>x+y,_=>0};", 3];
        yield return ["last_call", "switch(new Factory()){case(_,_) when false:return 0;case((var n,4),_):return n+4;default:return 0;}", 5];
        yield return ["generic", "return Read(new Mutable{X=3,Y=4});", 0];
        yield return ["generic_record", "return new Box<int>(3,4) switch{(var x,var y)=>x+y};", 0];
        yield return ["mutable_source", "Mutable value=new(){X=3,Y=4};int result=value switch{(var x,var y)=>x+y};return value.X==4?result:0;", 0];
        yield return ["continue", "int result=0;foreach(int i in new[]{0,1}){switch((i,7)){case(0,_):continue;case(_,var n):result=n;break;}}return result;", 1];
        yield return ["enclosing_owners", "return Combine(new Leaf{Value=1},(3,4) switch{(var x,var y)=>new Leaf{Value=x+y-1}},(true,0) switch{(true,var z)=>z,(false,_)=>0});", 2];
        yield return ["temporary_owner", "return ((3,4) switch{(var x,var y)=>new Leaf{Value=x+y}}).Value;", 1];
        yield return ["goto_parenthesized_null", "(int,int)? value=(3,4);switch(value){case(var x,var y):goto case null;case(null):return 7;}", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Switches_match_csharp_and_release_all_owners(string name, string body, int allocations)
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
    [InlineData("return (true,7) switch{(true,var x)=>x};", "SHP3021")]
    [InlineData("return (true,false) switch{(true,true)=>7,(false,false)=>0};", "SHP3021")]
    [InlineData("return (3,4) switch{(var x,var y) when x>0=>x+y};", "SHP3021")]
    [InlineData("return (3,4) switch{_=>7,(3,4)=>0};", "SHP3022")]
    [InlineData("return (true,7) switch{(true,_)=>7,(false,_)=>0,_=>0};", "SHP3022")]
    [InlineData("return (3,4) switch{(>0,_)=>7,(>1,_)=>0,_=>0};", "SHP3022")]
    [InlineData("return (3,4) switch{(var x,var x)=>7};", "SHP1003")]
    [InlineData("int x=0;return (3,4) switch{(var x,var y)=>7};", "SHP1003")]
    [InlineData("switch((3,4)){case(var x,var y):break;}return x;", "SHP1002")]
    [InlineData("int result;switch((3,4)){case(3,4):result=7;break;}return result;", "SHP2001")]
    [InlineData("switch((3,4)){case(3,4):case(var x,var y):return x+y;}return 0;", "SHP2001")]
    [InlineData("switch((3,4)){case(var x,var y):goto default;default:case(0,0):return x;}", "SHP1002")]
    [InlineData("switch((3,4)){case(var x,var y):int result=x+y;return result;}", "SHP3025")]
    [InlineData("return new Factory() switch{(var x,_)=>x.Value};", "SHP3029")]
    [InlineData("var value=(new Leaf{Value=3},4);int result=value switch{(_,_)=>7};return result+value.Item1.Value;", "OWN2001")]
    [InlineData("return (3,4) switch{(var x,var y,var z)=>7};", "SHP3052")]
    [InlineData("return (3,4) switch{(not var x,_)=>7,_=>0};", "SHP3020")]
    [InlineData("int result;return (3,4) switch{(3,4) when (result=7)==0=>0,_=>result};", "SHP2001")]
    [InlineData("switch((3,4)){case(>0 and var x,var y):default:return x;}", "SHP2001")]
    [InlineData("Mutable value;switch(value){default:return 7;}", "SHP2001")]
    public void Invalid_coverage_scopes_moves_and_captures_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Tuple_coverage_preserves_correlations_at_integer_boundaries()
    {
        var source = Source("int total=0;foreach(int a in new[]{(-2147483647-1),-1,0,1,2147483647}){foreach(int b in new[]{(-2147483647-1),-1,0,1,2147483647}){total+=(a,b) switch{(<0,<0)=>1,(<0,>=0)=>2,(>=0,<0)=>3,(>=0,>=0)=>4};}}return total;");
        Assert.Equal(70, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(70, compilation.Interpret());
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "cartesian_coverage" or "guard_output" or "owned_outputs" or "goto_nullable" or "continue")
        .SelectMany(row => new[]{false,true}.Select(optimize => row.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_switches_preserve_values(string name, string body, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_resource_events_preserve_enclosing_and_temporary_owners(bool optimize)
    {
        var bodies = Values().Where(row => (string)row[0] is "enclosing_owners" or "temporary_owner").Select(row => (string)row[1]);
        foreach (var body in bodies)
        {
            var compilation = FrontendTests.Compile(Source(body));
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
            var live = new Dictionary<nint, int>();
            var events = new List<string>();
            var errors = new List<string>();
            var allocations = 0;
            Observer observer = (kind, pointer, sizeOrSuccess) =>
            {
                if (kind == 0)
                {
                    var id = ++allocations;
                    if (pointer == 0 || sizeOrSuccess != 4 || !live.TryAdd(pointer, id)) errors.Add("invalid allocation");
                    events.Add($"allocate:Leaf#{id}");
                }
                else
                {
                    if (sizeOrSuccess == 0 || !live.Remove(pointer, out var id)) errors.Add("invalid free");
                    else events.Add($"drop:Leaf#{id}");
                }
            };
            var handle = NativeLibrary.Load(libraryPath);
            try
            {
                Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
                Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))());
                Assert.Empty(errors);
                Assert.Empty(live);
                Assert.Equal(reference.AllocationCount, allocations);
                Assert.Equal(reference.Events, events);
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
