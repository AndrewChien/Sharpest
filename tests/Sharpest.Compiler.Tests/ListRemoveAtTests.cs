using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListRemoveAtTests
{
    private static string Source(string body,string methods="")=>ListClearTests.Source(body,methods);
    private static object[] Case(string name,string body,int expected,int allocations,string methods="")=>
        [name,Source(body,methods),expected,allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("only","List<int> a=new(7);a.Add(3);a.RemoveAt(0);return a.Count+a.Capacity;",7,1);
        yield return Case("first","List<int> a=new(7);a.Add(3);a.Add(5);a.Add(7);a.RemoveAt(0);return a[0]*10+a[1]+a.Count+a.Capacity;",66,1);
        yield return Case("middle","List<int> a=new(7);a.Add(3);a.Add(5);a.Add(7);a.RemoveAt(1);return a[0]*10+a[1]+a.Count+a.Capacity;",46,1);
        yield return Case("last-count","List<int> a=new(7);a.Add(3);a.Add(5);a.Add(7);a.RemoveAt(a.Count-1);return a[0]*10+a[1]+a.Count+a.Capacity;",44,1);
        yield return Case("named","List<Leaf> a=Build(3);a.RemoveAt(index:1);return Sum(in a)+a.Count+a.Capacity;",9,4);
        yield return Case("owned-first","List<Leaf> a=Build(3);a.RemoveAt(0);return a[0].Value*10+a[1].Value;",23,4);
        yield return Case("owned-last","List<Leaf> a=Build(3);a.RemoveAt(2);return a[0].Value*10+a[1].Value;",12,4);
        yield return Case("owned-refill","List<Leaf> a=Build(2);a.RemoveAt(0);a.Add(Make(7));return a[0].Value*10+a[1].Value+a.Capacity;",29,4);
        yield return Case("owned-struct","List<Entry> a=new(3);a.Add(MakeEntry(1));a.Add(MakeEntry(7));a.Add(MakeEntry(11));a.RemoveAt(1);return a[0].Left.Value+a[1].Right.Value+a[1].Tag;",26,7);
        yield return Case("copy-struct","List<Point> a=new(3);a.Add(new(){X=1,Y=2});a.Add(new(){X=7,Y=8});a.Add(new(){X=11,Y=12});a.RemoveAt(0);return a[0].X+a[1].Y;",19,1);
        yield return Case("byte-index","List<byte> a=new(3);a.Add((byte)255);a.Add((byte)128);byte i=0;a.RemoveAt(i);return a[0];",128,1);
        yield return Case("char-index","List<char> a=new(3);a.Add((char)65535);a.Add((char)256);char i=(char)0;a.RemoveAt(i);return a[0]==(char)256?7:0;",7,1);
        yield return Case("bool","List<bool> a=new(3);a.Add(false);a.Add(true);a.Add(false);a.RemoveAt(0);return a[0]&&!a[1]?7:0;",7,1);
        yield return Case("remove-all","List<Leaf> a=Build(7);while(a.Count>0)a.RemoveAt(a.Count/2);a.Add(Make(7));return a[0].Value+a.Count+a.Capacity;",15,9);
        yield return Case("last-use","List<Leaf> a=Build(2);ref int item=ref a[0].Value;int n=item;a.RemoveAt(0);return n+a[0].Value;",3,3);
        yield return Case("view-last-use","List<int> a=new(3);a.Add(7);a.Add(11);var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);int n=view[0];a.RemoveAt(0);return n+a[0];",18,1);
        yield return Case("field","Shelf h=new(){Values=Build(3)};h.Values.RemoveAt(1);return Sum(in h.Values);",4,5);
        yield return Case("struct-field","Holder h=new(){Values=Build(3),Tag=7};h.Values.RemoveAt(1);return Sum(in h.Values)+h.Tag;",11,4);
        yield return Case("ref-call","List<Leaf> a=Build(3);Remove(ref a);return Sum(in a);",4,4,"static void Remove(ref List<Leaf> a){a.RemoveAt(1);}");
        yield return Case("generic-copy","List<int> a=new(3);a.Add(3);a.Add(7);Remove(ref a);return a[0];",7,1,"static void Remove<T>(ref List<T> a) where T:unmanaged{a.RemoveAt(0);}");
        yield return Case("generic-owned","List<Leaf> a=Build(3);Remove(ref a);return Sum(in a);",5,4,"static void Remove<T>(ref List<T> a){a.RemoveAt(0);}");
        yield return Case("receiver-and-index-once","List<Leaf> a=Build(3);int calls=0;int i=1;Get(ref a,ref calls).RemoveAt(Next(ref i));return calls*10+i+Sum(in a);",16,4,"static ref List<Leaf> Get(ref List<Leaf> a,ref int calls){calls++;return ref a;}");
        yield return Case("index-snapshot","List<int> a=new(3);a.Add(1);a.Add(7);a.Add(11);a.RemoveAt(a[0]);return a[0]+a[1];",12,1);
        yield return Case("temporary","Build(3).RemoveAt(1);return 7;",7,4);
        yield return Case("move-after","List<Leaf> a=Build(3);a.RemoveAt(1);List<Leaf> b=a;return Sum(in b);",4,4);
        yield return Case("clear-after","List<Leaf> a=Build(3);a.RemoveAt(1);a.Clear();a.Add(Make(7));return a[0].Value;",7,5);
        yield return Case("early-return","List<Leaf> a=Build(3);a.RemoveAt(1);if(a.Count==2)return Sum(in a);return 0;",4,4);
        yield return Case("dynamic-string","string x=\"x\";string y=\"y\";List<string> a=new(3);a.Add(x+y);a.Add(y+x);a.Add(\"z\");a.RemoveAt(0);return a[0]==\"yx\"&&a[1]==\"z\"?7:0;",7,3);
        yield return ["zero-sized",Source("List<Empty> a=new(7);a.Add(new());a.Add(new());a.RemoveAt(0);a.RemoveAt(0);a.Add(new());return a.Count+a.Capacity;").Replace("public class Leaf","public struct Empty{}public class Leaf"),8,0];
        yield return ["user-method",Source("Faux a=new();a.RemoveAt(index:7);return a.Value;").Replace("public class Leaf","public struct Faux{public int Value;public void RemoveAt(int index){Value=index;}}public class Leaf"),7,0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Ordered_removal_matches_csharp_and_releases_each_owner_once(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(expected,r.ExitCode);
        Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);
        Assert.Equal(0,r.ReallocationCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_removal_preserves_order_and_capacity(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("List<int> a=new();a.RemoveAt();return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveAt(0,1);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveAt(value:0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int i=0;a.RemoveAt(ref i);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveAt(true);return 0;","","SHP1004")]
    [InlineData("List<int> a; a.RemoveAt(0);return 0;","","SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.RemoveAt(0);return b.Count;","","OWN2001")]
    [InlineData("List<int> a=new();ref readonly List<int> b=ref a;b.RemoveAt(0);return 0;","","SHP3006")]
    [InlineData("return 0;","static void Bad(in List<int> a){a.RemoveAt(0);}","SHP3006")]
    [InlineData("List<Leaf> a=Build(3);ref Leaf item=ref a[2];a.RemoveAt(0);return item.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);ref readonly Leaf item=ref a[0];a.RemoveAt(2);return item.Value;","","OWN2002")]
    [InlineData("List<int> a=new(2);a.Add(7);var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);a.RemoveAt(0);return view[0];","","OWN2002")]
    [InlineData("List<int> a=new();return a.RemoveAt(0);","","SHP1004")]
    [InlineData("List<Leaf> a=Build(3);a.RemoveAt(Change(ref a));return 0;","static int Change(ref List<Leaf> a){a.Clear();return 0;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);a.RemoveAt(Consume(a));return 0;","static int Consume(List<Leaf> a){return a.Count-1;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);a.Add(Change(ref a));return 0;","static Leaf Change(ref List<Leaf> a){a.RemoveAt(0);return Make(7);}","OWN2002")]
    public void Invalid_calls_and_active_borrows_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()=>new[]{
        "List<Leaf> a=new();a.RemoveAt(0);return 0;",
        "List<Leaf> a=new(7);a.RemoveAt(0);return 0;",
        "List<Leaf> a=Build(3);a.RemoveAt(-1);return 0;",
        "List<Leaf> a=Build(3);a.RemoveAt(a.Count);return 0;",
        "List<Leaf> a=Build(3);a.RemoveAt(2147483647);return 0;",
        "List<Leaf> a=Build(3);a.RemoveAt(1);return a[2].Value;"
    }.SelectMany(b=>new[]{false,true}.Select(o=>new object[]{b,o}));
    [WindowsTheory] [MemberData(nameof(Panics))]
    public async Task Invalid_indices_panic_before_accessing_spare_storage(string body,bool optimize)
    {
        var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("List<Leaf> a=Build(3);a.RemoveAt(1);return Sum(in a);"),["a1:24","a2:4","a3:4","a4:4","d3","d2","d4","d1"]);
        yield return(Source("List<Leaf> a=Build(3);a.RemoveAt(0);a.RemoveAt(0);a.RemoveAt(0);return a.Capacity;"),["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]);
        yield return(Source("List<Leaf> a=Build(3);a.RemoveAt(2);a.Add(Make(7));return Sum(in a);"),["a1:24","a2:4","a3:4","a4:4","d4","a5:4","d2","d3","d5","d1"]);
        yield return(Source("List<Leaf> a=Build(1);a.Add(Make(2));a.Add(Make(3));a.RemoveAt(0);return Sum(in a);"),["a1:8","a2:4","a3:4","r1:16","a4:4","r1:32","d2","d3","d4","d1"]);
        yield return(Source("List<Entry> a=new(3);a.Add(MakeEntry(1));a.Add(MakeEntry(7));a.Add(MakeEntry(11));a.RemoveAt(1);return a[1].Tag;"),["a1:72","a2:4","a3:4","a4:4","a5:4","a6:4","a7:4","d4","d5","d2","d3","d6","d7","d1"]);
        yield return(Source("List<Leaf> a=Build(2);a.RemoveAt(0);a.Clear();a.Add(Make(7));return a[0].Value;"),["a1:16","a2:4","a3:4","d2","d3","a4:4","d4","d1"]);
        yield return(Source("Build(3).RemoveAt(1);return 7;"),["a1:24","a2:4","a3:4","a4:4","d3","d2","d4","d1"]);
        yield return(Source("string x=\"x\";string y=\"y\";List<string> a=new(3);a.Add(x+y);a.Add(y+x);a.Add(\"z\");a.RemoveAt(0);return a[0]==\"yx\"?7:0;"),["a1:48","a2:2","a3:2","d2","d3","d1"]);
        yield return(Source("List<int> a=new(7);a.Add(3);a.Add(5);a.Add(7);a.RemoveAt(0);a.RemoveAt(1);return a[0];"),["a1:28","d1"]);
        yield return(VariantCases.Source("List<Option<Leaf>> a=new(3);a.Add(Option<Leaf>.Some(New(7)));a.Add(Option<Leaf>.None);a.Add(Option<Leaf>.Some(New(11)));a.RemoveAt(0);a.RemoveAt(0);return a[0].IsSome?7:0;"),["a1:24","a2:4","a3:4","d2","d3","d1"]);
        yield return(VariantCases.Source("List<Result<Leaf,Leaf>> a=new(3);a.Add(Result<Leaf,Leaf>.Ok(New(7)));a.Add(Result<Leaf,Leaf>.Err(New(11)));a.RemoveAt(0);a.Clear();return 7;"),["a1:48","a2:4","a3:4","d2","d3","d1"]);
    }
}
