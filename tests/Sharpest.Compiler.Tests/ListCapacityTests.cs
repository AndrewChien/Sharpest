using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListCapacityTests
{
    internal static string Source(string body,string methods="")=>ListCases.Source(body)
        .Replace("public static int Main()",methods+"\npublic static int Main()");
    private static object[] Case(string name,string body,int expected,int allocations,int resizes=0,string methods="")=>
        [name,Source(body,methods),expected,allocations,resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("empty-zero","List<int> a=new();return a.EnsureCapacity(0);",0,0);
        yield return Case("empty-small","List<int> a=new();return a.EnsureCapacity(1);",4,1);
        yield return Case("empty-large","List<int> a=new();return a.EnsureCapacity(capacity:7);",7,1);
        yield return Case("no-shrink","List<int> a=new(8);return a.EnsureCapacity(0);",8,1);
        yield return Case("exact","List<int> a=new(8);return a.EnsureCapacity(8);",8,1);
        yield return Case("double","List<int> a=new(3);return a.EnsureCapacity(4);",6,1,1);
        yield return Case("large-request","List<int> a=new(3);return a.EnsureCapacity(13);",13,1,1);
        yield return Case("count-unchanged","List<int> a=new();a.EnsureCapacity(7);return a.Count;",0,1);
        yield return Case("scalar-prefix","List<int> a=new(1);a.Add(7);a.EnsureCapacity(5);return a.Count+a[0];",8,1,1);
        yield return Case("reserve-then-add","List<int> a=new();a.EnsureCapacity(7);for(int i=0;i<7;i++)a.Add(i);return a.Capacity+a[6];",13,1);
        yield return Case("repeated-noop","List<int> a=new();for(int i=0;i<7;i++)a.EnsureCapacity(7);return a.Capacity;",7,1);
        yield return Case("count-argument","List<int> a=new(1);a.Add(7);return a.EnsureCapacity(a.Count+6);",7,1,1);
        yield return Case("capacity-argument","List<int> a=new(3);return a.EnsureCapacity(a.Capacity+2);",6,1,1);
        yield return Case("argument-once","int n=0;List<int> a=new();a.EnsureCapacity(++n);return n;",1,1);
        yield return Case("byte-argument","byte n=7;List<byte> a=new();return a.EnsureCapacity(n);",7,1);
        yield return Case("char-argument","char n=(char)7;List<char> a=new();return a.EnsureCapacity(n);",7,1);
        yield return Case("bool-prefix","List<bool> a=new(1);a.Add(true);a.EnsureCapacity(5);return a[0]?a.Capacity:0;",5,1,1);
        yield return Case("copy-prefix","List<Point> a=new(1);a.Add(new(){X=7,Y=3});a.EnsureCapacity(5);return a[0].X;",7,1,1);
        yield return Case("owned-prefix","List<Leaf> a=Build(1);a.EnsureCapacity(7);return a[0].Value;",1,2,1);
        yield return Case("owned-struct","List<Entry> a=new(1);a.Add(MakeEntry(7));a.EnsureCapacity(5);return a[0].Left.Value;",7,3,1);
        yield return Case("early-return","List<Leaf> a=Build(1);a.EnsureCapacity(7);if(a.Count==1)return a[0].Value;return 0;",1,2,1);
        yield return Case("last-use","List<Leaf> a=Build(1);ref int item=ref a[0].Value;int n=item;a.EnsureCapacity(7);return n+a[0].Value;",2,2,1);
        yield return Case("owner-field","Shelf h=new(){Values=Build(1)};h.Values.EnsureCapacity(7);return h.Values[0].Value;",1,3,1);
        yield return Case("struct-field","Holder h=new(){Values=Build(1),Tag=7};h.Values.EnsureCapacity(7);return h.Values[0].Value;",1,2,1);
        yield return Case("ref-call","List<int> a=new();Reserve(ref a,7);return a.Capacity;",7,1,methods:"static void Reserve(ref List<int> a,int n){a.EnsureCapacity(n);}");
        yield return Case("generic-call","List<int> a=new();Reserve(ref a,7);a.Add(7);return a[0];",7,1,methods:"static void Reserve<T>(ref List<T> a,int n) where T:unmanaged{a.EnsureCapacity(n);}");
        yield return Case("receiver-order","List<int> a=new();int trace=0;int n=Get(ref a,ref trace).EnsureCapacity(Size(ref trace));return trace==12?n:0;",7,1,methods:"static ref List<int> Get(ref List<int> a,ref int trace){trace=trace*10+1;return ref a;}static int Size(ref int trace){trace=trace*10+2;return 7;}");
        yield return Case("temporary","return Build(1).EnsureCapacity(7);",7,2,1);
        yield return Case("move-after","List<Leaf> a=Build(1);a.EnsureCapacity(7);List<Leaf> b=a;return b[0].Value;",1,2,1);
        yield return ["zero-sized",Source("List<Empty> a=new();a.EnsureCapacity(7);a.Add(new());a.EnsureCapacity(9);return a.Count+a.Capacity;").Replace("public class Leaf","public struct Empty{}public class Leaf"),15,0,0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Capacity_values_and_resources_match_csharp(string name,string source,int expected,int allocations,int resizes)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        Assert.Equal(resizes,result.ReallocationCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_capacity_preserves_the_prefix(string name,string source,int expected,int allocations,int resizes,bool optimize)
    {
        _=allocations;_=resizes;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("List<int> a=new();a.EnsureCapacity();return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.EnsureCapacity(1,2);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.EnsureCapacity(size:7);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int n=7;a.EnsureCapacity(ref n);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.EnsureCapacity(true);return 0;","","SHP1004")]
    [InlineData("List<int> a;return a.EnsureCapacity(7);","","SHP2001")]
    [InlineData("List<int> a=new();int n;return a.EnsureCapacity(n);","","SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;return a.EnsureCapacity(7);","","OWN2001")]
    [InlineData("List<int> a=new();ref readonly List<int> b=ref a;return b.EnsureCapacity(7);","","SHP3006")]
    [InlineData("List<Leaf> a=Build(1);ref Leaf item=ref a[0];a.EnsureCapacity(7);return item.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);ref readonly Leaf item=ref a[0];a.EnsureCapacity(0);return item.Value;","","OWN2002")]
    [InlineData("return 0;","static void Bad(in List<int> a){a.EnsureCapacity(0);}","SHP3006")]
    [InlineData("List<int> a=new();return a.EnsureCapacity(Change(ref a));","static int Change(ref List<int> a){a.Add(7);return 8;}","OWN2002")]
    [InlineData("List<int> a=new();return a.EnsureCapacity(Consume(a));","static int Consume(List<int> a)=>a.Count;","OWN2002")]
    public void Invalid_calls_and_relocation_borrows_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()=>new[]{
        "List<int> a=new();return a.EnsureCapacity(-1);",
        "List<int> a=new(7);return a.EnsureCapacity(-1);",
        "List<int> a=new();a.EnsureCapacity(7);return a[0];"}
        .SelectMany(body=>new[]{false,true}.Select(o=>new object[]{body,o}));
    [WindowsTheory] [MemberData(nameof(Panics))]
    public async Task Negative_capacity_and_spare_element_reads_panic(string body,bool optimize)
    {
        var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Zero_sized_capacity_growth_saturates_without_allocating_payload(bool optimize)
    {
        var source=ZeroSizedTests.Source("List<Empty> a=new(1073741824);int n=a.EnsureCapacity(1073741825);return n==2147483647&&a.Count==0&&a.EnsureCapacity(0)==n?7:0;");
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"saturate.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData(true,1,68,68)] [InlineData(false,5,248,128)]
    public void Reserving_a_discovered_batch_reduces_resize_requests(bool reserve,int resizes,long requested,long peak)
    {
        var c=FrontendTests.Compile(Source("List<int> a=new(1);a.Add(7);"+(reserve?"a.EnsureCapacity(17);":"")+"for(int i=1;i<17;i++)a.Add(i);int n=0;foreach(int value in a)n+=value;return n;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var result=c.InterpretWithResources();
        Assert.Equal(143,result.ExitCode);Assert.Equal(1,result.AllocationCount);Assert.Equal(1,result.DropCount);
        Assert.Equal(4,result.TotalAllocatedPayloadBytes);Assert.Equal(resizes,result.ReallocationCount);
        Assert.Equal(requested,result.TotalReallocatedPayloadBytes);Assert.Equal(peak,result.PeakLivePayloadBytes);
    }

    [WindowsTheory]
    [InlineData(false,false)] [InlineData(true,false)] [InlineData(false,true)] [InlineData(true,true)]
    public async Task Reserve_allocation_or_reallocation_failure_terminates(bool optimize,bool existing)
    {
        var c=FrontendTests.Compile(Source("List<int> a=new("+(existing?"1":"0")+");return a.EnsureCapacity(7);"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var ir=c.EmitLlvm();
        string call=existing?"%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)":"%object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)";
        Assert.Contains(call,ir);ir=ir.Replace(call,(existing?"%resized":"%object")+" = inttoptr i64 0 to ptr")
            .Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","")
            .Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","").Replace("ptr allocptr %object","ptr %object");
        using var directory=new TestDirectory();var obj=Path.Combine(directory.Path,"failed.obj");var exe=Path.Combine(directory.Path,"failed.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,c.Lir!.Types);var toolchain=NativeToolchain.Discover();
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,toolchain.Kernel32Path]);
        Assert.Equal(0,link.ExitCode);Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("List<int> a=new();a.EnsureCapacity(0);return 7;"),[]);
        yield return (Source("List<int> a=new();a.EnsureCapacity(7);for(int i=0;i<7;i++)a.Add(i);return 7;"),["a1:28","d1"]);
        yield return (Source("List<Leaf> a=Build(1);a.EnsureCapacity(7);return 7;"),["a1:8","a2:4","r1:56","d2","d1"]);
        yield return (Source("List<Entry> a=new(1);a.Add(MakeEntry(7));a.EnsureCapacity(5);return 7;"),["a1:24","a2:4","a3:4","r1:120","d2","d3","d1"]);
        yield return (Source("List<Leaf> a=Build(1);a.EnsureCapacity(7);if(a.Count==1)return 7;return 0;"),["a1:8","a2:4","r1:56","d2","d1"]);
        yield return (Source("List<int> a=new(7);a.Add(7);a.EnsureCapacity(1);a.EnsureCapacity(7);return 7;"),["a1:28","d1"]);
        yield return (Source("List<int> a=new(1);a.Add(7);a.EnsureCapacity(17);for(int i=1;i<17;i++)a.Add(i);return 7;"),["a1:4","r1:68","d1"]);
        yield return (Source("List<int> a=new(1);a.Add(7);for(int i=1;i<17;i++)a.Add(i);return 7;"),["a1:4","r1:8","r1:16","r1:32","r1:64","r1:128","d1"]);
        yield return (ZeroSizedTests.Source("List<Empty> a=new();a.EnsureCapacity(7);a.Add(new());a.EnsureCapacity(9);return 7;"),[]);
    }
}
