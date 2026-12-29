using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListInsertTests
{
    private static string Source(string body,string methods="")=>ListClearTests.Source(body,methods);
    private static object[] Case(string name,string body,int expected,int allocations,int resizes=0,string methods="")=>
        [name,Source(body,methods),expected,allocations,resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("empty","List<int> a=new();a.Insert(0,7);return a[0]+a.Count+a.Capacity;",12,1);
        yield return Case("reserved","List<int> a=new(7);a.Insert(index:0,item:11);return a[0]+a.Count+a.Capacity;",19,1);
        foreach(var index in new[]{0,1,3})
            yield return Case("owned-"+index,$"List<Leaf> a=Build(3);a.Insert({index},Make(7));return a[0].Value*10+a[1].Value+a[2].Value+a[3].Value+a.Count+a.Capacity;",index==0?86:32,5,1);
        yield return Case("repeated-growth","List<int> a=new(1);for(int i=0;i<17;i++)a.Insert(0,i);return a[0]+a[16]+a.Count+a.Capacity;",65,1,5);
        yield return Case("copy-struct","List<Point> a=new(1);a.Add(new(){X=1,Y=2});a.Insert(0,new(){X=7,Y=11});return a[0].X+a[0].Y+a[1].Y;",20,1,1);
        yield return Case("owned-struct","List<Entry> a=new(1);a.Add(MakeEntry(1));a.Insert(0,MakeEntry(7));return a[0].Left.Value+a[0].Right.Value+a[1].Tag;",18,5,1);
        yield return Case("byte","List<byte> a=new(1);a.Add((byte)255);byte i=0;a.Insert(i,(byte)128);return a[0]+a[1];",383,1,1);
        yield return Case("char","List<char> a=new(1);a.Add((char)65535);char i=(char)1;a.Insert(i,(char)55296);return a[0]==(char)65535&&a[1]==(char)55296?7:0;",7,1,1);
        yield return Case("bool","List<bool> a=new(1);a.Add(false);a.Insert(0,true);return a[0]&&!a[1]?7:0;",7,1,1);
        yield return Case("read-count","List<int> a=new();a.Insert(a.Count,a.Capacity);a.Insert(a.Count,a.Capacity);return a[0]+a[1];",4,1);
        yield return Case("copy-element","List<int> a=new(1);a.Add(7);a.Insert(0,a[0]);return a[0]+a[1];",14,1,1);
        yield return Case("owned-snapshot","List<Leaf> a=Build(1);a.Insert(a.Count,Make(a[0].Value+6));return Sum(in a);",8,3,1);
        yield return Case("arguments-once","List<int> a=new();int i=0;a.Insert(Next(ref i),Next(ref i));return a[0]+i;",3,1);
        yield return Case("reversed-once","List<int> a=new(1);a.Add(7);int i=0;a.Insert(item:Next(ref i),index:Next(ref i));return a[0]+a[1]+i;",9,1,1);
        yield return Case("index-snapshot","List<int> a=new(2);a.Add(7);int i=0;a.Insert(i,i=1);return a[0]*10+a[1]+i;",18,1);
        yield return Case("item-snapshot","List<int> a=new(2);a.Add(7);int i=9;a.Insert(item:i,index:i=0);return a[0]+a[1]+i;",16,1);
        const string trace="static ref List<int> Get(ref List<int> a,ref int trace){trace=1;return ref a;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("receiver-order","List<int> a=new();int trace=0;Get(ref a,ref trace).Insert(Arg(ref trace,2,0),Arg(ref trace,3,7));return trace+a[0];",130,1,methods:trace);
        yield return Case("reversed-order","List<int> a=new();int trace=0;Get(ref a,ref trace).Insert(item:Arg(ref trace,2,7),index:Arg(ref trace,3,0));return trace+a[0];",130,1,methods:trace);
        yield return Case("named-in-position","List<int> a=new();a.Insert(index:0,7);return a[0];",7,1);
        yield return Case("named-item","List<int> a=new();a.Insert(0,item:7);return a[0];",7,1);
        yield return Case("default","List<int> a=new();a.Insert(default,default);return a[0]+a.Count;",1,1);
        yield return Case("field","Shelf h=new(){Values=Build(1)};h.Values.Insert(0,Make(7));return Sum(in h.Values);",8,4,1);
        yield return Case("struct-field","Holder h=new(){Values=Build(1),Tag=7};h.Values.Insert(1,Make(11));return Sum(in h.Values)+h.Tag;",19,3,1);
        yield return Case("ref","List<Leaf> a=Build(1);Insert(ref a,Make(7));return Sum(in a);",8,3,1,"static void Insert(ref List<Leaf> a,Leaf item){a.Insert(0,item);}");
        yield return Case("generic-copy","List<int> a=new();Insert(ref a,7);return a[0];",7,1,methods:"static void Insert<T>(ref List<T> a,T item) where T:unmanaged{a.Insert(item:item,index:0);}");
        yield return Case("generic-owned","List<Leaf> a=new();Insert(ref a,Make(7));return a[0].Value;",7,2,methods:"static void Insert<T>(ref List<T> a,T item){a.Insert(item:item,index:0);}");
        yield return Case("last-use","List<Leaf> a=Build(1);ref int v=ref a[0].Value;int n=v;a.Insert(0,Make(7));return n+a[1].Value;",2,3,1);
        yield return Case("view-last-use","List<int> a=new(1);a.Add(7);var v=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);int n=v[0];a.Insert(0,11);return n+a[1];",14,1,1);
        yield return Case("temporary","Build(1).Insert(0,Make(7));return 7;",7,3,1);
        yield return Case("move-item","List<Leaf> a=new();Leaf v=Make(7);a.Insert(0,v);return a[0].Value;",7,2);
        yield return Case("move-after","List<Leaf> a=Build(1);a.Insert(0,Make(7));List<Leaf> b=a;return Sum(in b);",8,3,1);
        yield return Case("clear-after","List<Leaf> a=Build(1);a.Insert(0,Make(7));a.Clear();return a.Count+a.Capacity;",2,3,1);
        yield return Case("remove-after","List<Leaf> a=Build(2);a.Insert(1,Make(7));a.RemoveRange(0,2);return a[0].Value;",2,4,1);
        yield return Case("early-return","List<Leaf> a=Build(1);a.Insert(0,Make(7));if(a.Count==2)return Sum(in a);return 0;",8,3,1);
        yield return Case("dynamic-string","string x=\"x\";string y=\"y\";List<string> a=new(1);a.Add(x+y);a.Insert(0,y+x);return a[0]==\"yx\"&&a[1]==\"xy\"?7:0;",7,3,1);
        yield return ["zero-sized",Source("List<Empty> a=new();for(int i=0;i<9;i++)a.Insert(0,new());return a.Count+a.Capacity;").Replace("public class Leaf","public struct Empty{}public class Leaf"),25,0,0];
        yield return ["user-method",Source("Faux a=new();a.Insert(item:3,index:4);return a.Value;").Replace("public class Leaf","public struct Faux{public int Value;public void Insert(int index,int item){Value=index+item;}}public class Leaf"),7,0,0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Insertion_matches_csharp_and_moves_owners_once(string name,string source,int expected,int allocations,int resizes)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(expected,r.ExitCode);
        Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);Assert.Equal(resizes,r.ReallocationCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_insertion_preserves_order_after_growth(string name,string source,int expected,int allocations,int resizes,bool optimize)
    {
        _=allocations;_=resizes;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("List<int> a=new();a.Insert();return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(0,0,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(value:0,item:0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(index:0,index:0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(item:0,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int i=0;a.Insert(ref i,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int i=0;a.Insert(0,in i);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Insert(true,0);return 0;","","SHP1004")]
    [InlineData("List<int> a=new();a.Insert(0,false);return 0;","","SHP1004")]
    [InlineData("List<int> a;a.Insert(0,7);return 0;","","SHP2001")]
    [InlineData("List<int> a=new();int v;a.Insert(0,v);return 0;","","SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.Insert(0,7);return b.Count;","","OWN2001")]
    [InlineData("List<int> a=new();ref readonly List<int> b=ref a;b.Insert(0,7);return 0;","","SHP3006")]
    [InlineData("return 0;","static void Bad(in List<int> a){a.Insert(0,7);}","SHP3006")]
    [InlineData("List<Leaf> a=Build(1);ref Leaf v=ref a[0];a.Insert(0,Make(7));return v.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);ref readonly Leaf v=ref a[0];a.Insert(0,Make(7));return v.Value;","","OWN2002")]
    [InlineData("List<int> a=new(1);a.Add(7);var v=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);a.Insert(0,11);return v[0];","","OWN2002")]
    [InlineData("List<int> a=new();return a.Insert(0,7);","","SHP1004")]
    [InlineData("List<Leaf> a=Build(1);a.Insert(Change(ref a),Make(7));return 0;","static int Change(ref List<Leaf> a){a.Clear();return 0;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);a.Insert(0,Change(ref a));return 0;","static Leaf Change(ref List<Leaf> a){a.Insert(0,Make(7));return Make(11);}","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);a.Insert(0,Consume(a));return 0;","static Leaf Consume(List<Leaf> a){return Make(a.Count);}","OWN2002")]
    [InlineData("List<Leaf> a=new();Leaf v=Make(7);a.Insert(0,v);a.Insert(0,v);return 0;","","OWN2001")]
    [InlineData("List<Leaf> a=Build(1);a.Insert(0,a[0]);return 0;","","SHP3014")]
    public void Invalid_calls_and_conflicting_borrows_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()=>new[]{-1,int.MinValue,2,int.MaxValue}
        .SelectMany(i=>new[]{false,true}.Select(o=>new object[]{i,o}));
    [WindowsTheory] [MemberData(nameof(Panics))]
    public async Task Invalid_indices_panic_before_growth(int index,bool optimize)
    {
        var c=FrontendTests.Compile(Source($"List<Leaf> a=Build(1);a.Insert({index},Make(7));return 0;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Fact]
    public void Helper_checks_before_growth_and_moves_suffix_once()
    {
        var c=FrontendTests.Compile(Source("List<int> a=new();a.Insert(0,7);return a[0];"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var ir=c.EmitLlvm();
        var helper=ir[ir.IndexOf("define internal void @sharpest_list_insert",StringComparison.Ordinal)..];
        helper=helper[..helper.IndexOf("\n}",StringComparison.Ordinal)];
        Assert.True(helper.IndexOf("%valid = icmp ule",StringComparison.Ordinal)<helper.IndexOf("%full =",StringComparison.Ordinal));
        Assert.Equal(1,helper.Split("call void @llvm.memmove").Length-1);
        Assert.Contains("%storage = phi ptr [ %data, %check ], [ %allocation, %install ]",helper);
        Assert.DoesNotContain("sharpest_list_insert",FrontendTests.Compile(Source("return 7;")).EmitLlvm());
        var zst=FrontendTests.Compile(ZeroSizedTests.Source("List<Empty> a=new();a.Insert(0,new());return a.Count;"));
        Assert.True(zst.Success,string.Join("\n",zst.Diagnostics));Assert.DoesNotContain("call void @llvm.memmove",zst.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false,false)] [InlineData(false,true)] [InlineData(true,false)] [InlineData(true,true)]
    public async Task Allocation_failure_terminates_without_writing(bool existing,bool optimize)
    {
        var c=FrontendTests.Compile(Source(existing?"List<int> a=new(1);a.Add(7);a.Insert(0,11);return 0;":"List<int> a=new();a.Insert(0,11);return 0;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var ir=c.EmitLlvm();
        var call=existing?"%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)":"%object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)";
        Assert.Contains(call,ir);ir=ir.Replace(call,(existing?"%resized":"%object")+" = inttoptr i64 0 to ptr")
            .Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","")
            .Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","").Replace("ptr allocptr %object","ptr %object");
        await RunInjected(ir,c,optimize,70);
    }

    [WindowsTheory] [InlineData(false,false)] [InlineData(false,true)] [InlineData(true,false)] [InlineData(true,true)]
    public async Task Capacity_saturates_and_full_limit_panics(bool full,bool optimize)
    {
        // Inject only the helper's old count to exercise huge logical ZST lists without billions of calls.
        var count=full?int.MaxValue:1073741824;
        var c=FrontendTests.Compile(ZeroSizedTests.Source($"List<Empty> a=new({count});a.Insert(0,new());return a.Count==1073741825&&a.Capacity==int.MaxValue?7:0;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var ir=c.EmitLlvm();
        var start=ir.IndexOf("define internal void @sharpest_list_insert",StringComparison.Ordinal);
        var end=ir.IndexOf("\n}",start,StringComparison.Ordinal);var helper=ir[start..end];
        Assert.Equal(1,helper.Split("%count = extractvalue %sharpest.list %old, 1").Length-1);
        ir=ir[..start]+helper.Replace("%count = extractvalue %sharpest.list %old, 1",$"%count = add i32 {count}, 0")+ir[end..];
        await RunInjected(ir,c,optimize,full?70:7);
    }

    private static async Task RunInjected(string ir,Compilation c,bool optimize,int expected)
    {
        using var directory=new TestDirectory();var obj=Path.Combine(directory.Path,"injected.obj");var exe=Path.Combine(directory.Path,"injected.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,c.Lir!.LayoutTypes);var toolchain=NativeToolchain.Discover();
        var runtime=toolchain.RuntimeLibraryPath!;var memory=Path.Combine(Path.GetDirectoryName(runtime)!,"libvcruntime.lib");
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,toolchain.Kernel32Path,runtime,memory]);
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("List<Leaf> a=new();a.Insert(0,Make(7));return a[0].Value;"),["a1:4","a2:32","d1","d2"]);
        yield return(Source("List<Leaf> a=new(3);a.Add(Make(1));a.Add(Make(2));a.Insert(1,Make(7));return Sum(in a);"),["a1:24","a2:4","a3:4","a4:4","d2","d4","d3","d1"]);
        foreach(var index in new[]{0,1,2})
            yield return(Source($"List<Leaf> a=Build(2);a.Insert({index},Make(7));return Sum(in a);"),
                new[]{"a1:16","a2:4","a3:4","a4:4","r1:32"}.Concat(index==0?new[]{"d4","d2","d3","d1"}:index==1?new[]{"d2","d4","d3","d1"}:new[]{"d2","d3","d4","d1"}).ToArray());
        yield return(Source("List<Entry> a=new(1);a.Add(MakeEntry(1));a.Insert(0,MakeEntry(7));return a[0].Tag;"),["a1:24","a2:4","a3:4","a4:4","a5:4","r1:48","d4","d5","d2","d3","d1"]);
        yield return(Source("List<Leaf> a=Build(1);a.Insert(0,Make(7));a[0]=Make(11);a.Clear();return a.Capacity;"),["a1:8","a2:4","a3:4","r1:16","a4:4","d3","d4","d2","d1"]);
        yield return(Source("List<Leaf> a=Build(2);a.Insert(1,Make(7));a.RemoveRange(0,2);return a[0].Value;"),["a1:16","a2:4","a3:4","a4:4","r1:32","d2","d4","d3","d1"]);
        yield return(Source("Build(1).Insert(0,Make(7));return 7;"),["a1:8","a2:4","a3:4","r1:16","d3","d2","d1"]);
        yield return(Source("List<Leaf> a=Build(1);a.Insert(0,Make(7));if(a.Count==2)return Sum(in a);return 0;"),["a1:8","a2:4","a3:4","r1:16","d3","d2","d1"]);
        yield return(Source("List<Leaf> a=Build(1);a.Insert(0,Make(7));int sum=0;foreach(var item in a.IntoIter())sum+=item.Value;return sum;"),["a1:8","a2:4","a3:4","r1:16","d3","d2","d1"]);
        yield return(Source("string x=\"x\";string y=\"y\";List<string> a=new(1);a.Add(x+y);a.Insert(0,y+x);return a[0]==\"yx\"?7:0;"),["a1:16","a2:2","a3:2","r1:32","d3","d2","d1"]);
        yield return(VariantCases.Source("List<Option<Leaf>> a=new(1);a.Add(Option<Leaf>.Some(New(7)));a.Insert(0,Option<Leaf>.None);return a.Count;"),["a1:8","a2:4","r1:16","d2","d1"]);
        yield return(VariantCases.Source("List<Result<Leaf,Leaf>> a=new(1);a.Add(Result<Leaf,Leaf>.Ok(New(7)));a.Insert(0,Result<Leaf,Leaf>.Err(New(11)));return a.Count;"),["a1:16","a2:4","a3:4","r1:32","d3","d2","d1"]);
        yield return(ZeroSizedTests.Source("List<Empty> a=new();for(int i=0;i<9;i++)a.Insert(0,new());return 7;"),[]);
    }
}
