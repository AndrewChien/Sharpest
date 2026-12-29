using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListRemoveRangeTests
{
    private static string Source(string body,string methods="")=>ListClearTests.Source(body,methods);
    private static object[] Case(string name,string body,int expected,int allocations,string methods="")=>
        [name,Source(body,methods),expected,allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("empty","List<int> a=new();a.RemoveRange(0,0);return a.Count+a.Capacity;",0,0);
        yield return Case("reserved-empty","List<int> a=new(7);a.RemoveRange(index:0,count:0);return a.Count+a.Capacity;",7,1);
        foreach(var index in new[]{0,2,4})
            yield return Case("zero-"+index,$"List<Leaf> a=Build(4);a.RemoveRange({index},0);return Sum(in a)+a.Count+a.Capacity;",18,5);
        yield return Case("prefix","List<Leaf> a=Build(4);a.RemoveRange(0,2);return Sum(in a)+a.Count+a.Capacity;",13,5);
        yield return Case("middle","List<Leaf> a=Build(4);a.RemoveRange(1,2);return a[0].Value*10+a[1].Value;",14,5);
        yield return Case("suffix","List<Leaf> a=Build(4);a.RemoveRange(2,2);return a[0].Value*10+a[1].Value;",12,5);
        yield return Case("all","List<Leaf> a=Build(4);a.RemoveRange(0,a.Count);return a.Count+a.Capacity;",4,5);
        yield return Case("refill","List<Leaf> a=Build(4);a.RemoveRange(1,3);a.Add(Make(7));a.Add(Make(8));return Sum(in a)+a.Count+a.Capacity;",23,7);
        yield return Case("repeat","List<Leaf> a=Build(7);a.RemoveRange(2,3);a.RemoveRange(1,2);return Sum(in a)+a.Count+a.Capacity;",17,8);
        yield return Case("copy","List<int> a=new(7);for(int i=1;i<=5;i++)a.Add(i);a.RemoveRange(1,3);return a[0]*10+a[1]+a.Count+a.Capacity;",24,1);
        yield return Case("copy-struct","List<Point> a=new(3);a.Add(new(){X=1,Y=2});a.Add(new(){X=7,Y=8});a.Add(new(){X=11,Y=12});a.RemoveRange(0,2);return a[0].X+a[0].Y;",23,1);
        yield return Case("owned-struct","List<Entry> a=new(3);a.Add(MakeEntry(1));a.Add(MakeEntry(7));a.Add(MakeEntry(11));a.RemoveRange(0,2);return a[0].Left.Value+a[0].Right.Value+a[0].Tag;",36,7);
        yield return Case("byte-char","List<byte> a=new(3);a.Add((byte)255);a.Add((byte)128);a.Add((byte)7);byte i=0;char n=(char)2;a.RemoveRange(i,n);return a[0];",7,1);
        yield return Case("char","List<char> a=new(3);a.Add((char)65535);a.Add((char)256);a.Add((char)55296);a.RemoveRange(0,2);return a[0]==(char)55296?7:0;",7,1);
        yield return Case("bool","List<bool> a=new(3);a.Add(false);a.Add(true);a.Add(false);a.RemoveRange(0,2);return !a[0]?7:0;",7,1);
        yield return Case("snapshots","List<Leaf> a=Build(4);a.RemoveRange(a[0].Value-1,a[1].Value);return Sum(in a);",7,5);
        yield return Case("arguments-once","List<Leaf> a=Build(3);int i=0;a.RemoveRange(Next(ref i),Next(ref i));return Sum(in a)+i;",7,4);
        yield return Case("reversed-once","List<Leaf> a=Build(3);int i=0;a.RemoveRange(count:Next(ref i),index:Next(ref i));return Sum(in a)+i;",8,4);
        const string trace="static ref List<Leaf> Get(ref List<Leaf> a,ref int trace){trace=1;return ref a;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("receiver-order","List<Leaf> a=Build(4);int trace=0;Get(ref a,ref trace).RemoveRange(Arg(ref trace,2,0),Arg(ref trace,3,2));return trace+Sum(in a);",130,5,trace);
        yield return Case("reversed-order","List<Leaf> a=Build(4);int trace=0;Get(ref a,ref trace).RemoveRange(count:Arg(ref trace,2,2),index:Arg(ref trace,3,0));return trace+Sum(in a);",130,5,trace);
        yield return Case("argument-snapshot","List<Leaf> a=Build(4);int i=1;a.RemoveRange(i,i=2);return Sum(in a)+i;",7,5);
        yield return Case("count-snapshot","List<Leaf> a=Build(4);int n=2;a.RemoveRange(count:n,index:n=1);return Sum(in a)+n;",6,5);
        yield return Case("named-in-position","List<Leaf> a=Build(4);a.RemoveRange(index:1,2);return Sum(in a);",5,5);
        yield return Case("named-count","List<Leaf> a=Build(4);a.RemoveRange(1,count:2);return Sum(in a);",5,5);
        yield return Case("default","List<Leaf> a=Build(3);a.RemoveRange(default,default);return Sum(in a);",6,4);
        yield return Case("field","Shelf h=new(){Values=Build(4)};h.Values.RemoveRange(1,2);return Sum(in h.Values);",5,6);
        yield return Case("struct-field","Holder h=new(){Values=Build(4),Tag=7};h.Values.RemoveRange(1,2);return Sum(in h.Values)+h.Tag;",12,5);
        yield return Case("ref","List<Leaf> a=Build(4);Remove(ref a);return Sum(in a);",5,5,"static void Remove(ref List<Leaf> a){a.RemoveRange(1,2);}");
        yield return Case("generic-copy","List<int> a=new(3);a.Add(3);a.Add(5);a.Add(7);Remove(ref a);return a[0];",7,1,"static void Remove<T>(ref List<T> a) where T:unmanaged{a.RemoveRange(count:2,index:0);}");
        yield return Case("generic-owned","List<Leaf> a=Build(3);Remove(ref a);return Sum(in a);",3,4,"static void Remove<T>(ref List<T> a){a.RemoveRange(count:2,index:0);}");
        yield return Case("last-use","List<Leaf> a=Build(3);ref int v=ref a[1].Value;int n=v;a.RemoveRange(0,2);return n+a[0].Value;",5,4);
        yield return Case("view-last-use","List<int> a=new(3);a.Add(1);a.Add(7);a.Add(11);var v=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);int n=v[0];a.RemoveRange(0,2);return n+a[0];",12,1);
        yield return Case("temporary","Build(3).RemoveRange(1,2);return 7;",7,4);
        yield return Case("move-after","List<Leaf> a=Build(4);a.RemoveRange(1,2);List<Leaf> b=a;return Sum(in b);",5,5);
        yield return Case("clear-after","List<Leaf> a=Build(4);a.RemoveRange(1,2);a.Clear();a.Add(Make(7));return a[0].Value;",7,6);
        yield return Case("early-return","List<Leaf> a=Build(4);a.RemoveRange(1,2);if(a.Count==2)return Sum(in a);return 0;",5,5);
        yield return Case("dynamic-string","string x=\"x\";string y=\"y\";List<string> a=new(3);a.Add(x+y);a.Add(y+x);a.Add(\"z\");a.RemoveRange(0,2);return a[0]==\"z\"?7:0;",7,3);
        yield return ["zero-sized",Source("List<Empty> a=new(7);a.Add(new());a.Add(new());a.Add(new());a.RemoveRange(0,2);a.RemoveRange(1,0);return a.Count+a.Capacity;").Replace("public class Leaf","public struct Empty{}public class Leaf"),8,0];
        yield return ["user-method",Source("Faux a=new();a.RemoveRange(count:3,index:4);return a.Value;").Replace("public class Leaf","public struct Faux{public int Value;public void RemoveRange(int index,int count){Value=index+count;}}public class Leaf"),7,0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Range_removal_matches_csharp_and_releases_owners_once(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(expected,r.ExitCode);
        Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);Assert.Equal(0,r.ReallocationCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_range_removal_preserves_order_and_storage(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("List<int> a=new();a.RemoveRange();return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(0,0,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(value:0,count:0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(index:0,index:0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(count:0,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int i=0;a.RemoveRange(ref i,0);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();int i=0;a.RemoveRange(0,in i);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.RemoveRange(true,0);return 0;","","SHP1004")]
    [InlineData("List<int> a=new();a.RemoveRange(0,false);return 0;","","SHP1004")]
    [InlineData("List<int> a;a.RemoveRange(0,0);return 0;","","SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.RemoveRange(0,0);return b.Count;","","OWN2001")]
    [InlineData("List<int> a=new();ref readonly List<int> b=ref a;b.RemoveRange(0,0);return 0;","","SHP3006")]
    [InlineData("return 0;","static void Bad(in List<int> a){a.RemoveRange(0,0);}","SHP3006")]
    [InlineData("List<Leaf> a=Build(4);ref Leaf item=ref a[3];a.RemoveRange(1,2);return item.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(4);ref readonly Leaf item=ref a[0];a.RemoveRange(1,2);return item.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(4);ref Leaf item=ref a[0];a.RemoveRange(0,0);return item.Value;","","OWN2002")]
    [InlineData("List<int> a=new(2);a.Add(7);var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);a.RemoveRange(0,1);return view[0];","","OWN2002")]
    [InlineData("List<int> a=new();return a.RemoveRange(0,0);","","SHP1004")]
    [InlineData("List<Leaf> a=Build(3);a.RemoveRange(Change(ref a),0);return 0;","static int Change(ref List<Leaf> a){a.Clear();return 0;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);a.RemoveRange(0,Change(ref a));return 0;","static int Change(ref List<Leaf> a){a.RemoveRange(0,0);return 0;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);a.RemoveRange(0,Consume(a));return 0;","static int Consume(List<Leaf> a){return a.Count;}","OWN2002")]
    [InlineData("List<Leaf> a=Build(3);a.Add(Change(ref a));return 0;","static Leaf Change(ref List<Leaf> a){a.RemoveRange(0,1);return Make(7);}","OWN2002")]
    public void Invalid_calls_and_conflicting_borrows_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()=>new[]{(0,1),(4,0),(3,1),(-1,0),(0,-1),(2,2),
        (int.MaxValue,0),(0,int.MaxValue),(1,int.MaxValue),(int.MaxValue,int.MaxValue),(int.MinValue,0),(0,int.MinValue)}
        .SelectMany(p=>new[]{false,true}.Select(o=>new object[]{p.Item1,p.Item2,o}));
    [WindowsTheory] [MemberData(nameof(Panics))]
    public async Task Invalid_ranges_panic_before_touching_storage(int index,int count,bool optimize)
    {
        var body=$"List<Leaf> a={(index==0&&count==1?"new(7)":"Build(3)")};a.RemoveRange({index},{count});return 0;";
        var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("List<Leaf> a=Build(5);a.RemoveRange(1,3);return Sum(in a);"),["a1:40","a2:4","a3:4","a4:4","a5:4","a6:4","d3","d4","d5","d2","d6","d1"]);
        yield return(Source("List<Leaf> a=Build(3);a.RemoveRange(0,3);return a.Count;"),["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]);
        yield return(Source("List<Leaf> a=Build(3);a.RemoveRange(3,0);return Sum(in a);"),["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]);
        yield return(Source("List<Leaf> a=new(3);a.RemoveRange(0,0);return a.Capacity;"),["a1:24","d1"]);
        yield return(Source("List<Leaf> a=Build(4);a.RemoveRange(2,2);return Sum(in a);"),["a1:32","a2:4","a3:4","a4:4","a5:4","d4","d5","d2","d3","d1"]);
        yield return(Source("List<Leaf> a=Build(1);a.Add(Make(2));a.Add(Make(3));a.Add(Make(4));a.RemoveRange(1,2);return Sum(in a);"),["a1:8","a2:4","a3:4","r1:16","a4:4","r1:32","a5:4","d3","d4","d2","d5","d1"]);
        yield return(Source("List<Entry> a=new(3);a.Add(MakeEntry(1));a.Add(MakeEntry(7));a.Add(MakeEntry(11));a.RemoveRange(0,2);return a[0].Tag;"),["a1:72","a2:4","a3:4","a4:4","a5:4","a6:4","a7:4","d2","d3","d4","d5","d6","d7","d1"]);
        yield return(Source("List<Leaf> a=Build(3);a.RemoveRange(0,2);a.Add(Make(7));a.Clear();return a.Capacity;"),["a1:24","a2:4","a3:4","a4:4","d2","d3","a5:4","d4","d5","d1"]);
        yield return(Source("Build(3).RemoveRange(1,2);return 7;"),["a1:24","a2:4","a3:4","a4:4","d3","d4","d2","d1"]);
        yield return(Source("string x=\"x\";string y=\"y\";List<string> a=new(3);a.Add(x+y);a.Add(y+x);a.Add(\"z\");a.RemoveRange(0,2);return a[0]==\"z\"?7:0;"),["a1:48","a2:2","a3:2","d2","d3","d1"]);
        yield return(VariantCases.Source("List<Option<Leaf>> a=new(3);a.Add(Option<Leaf>.Some(New(7)));a.Add(Option<Leaf>.None);a.Add(Option<Leaf>.Some(New(11)));a.RemoveRange(0,2);return a[0].IsSome?7:0;"),["a1:24","a2:4","a3:4","d2","d3","d1"]);
        yield return(VariantCases.Source("List<Result<Leaf,Leaf>> a=new(3);a.Add(Result<Leaf,Leaf>.Ok(New(7)));a.Add(Result<Leaf,Leaf>.Err(New(11)));a.RemoveRange(0,2);return a.Count;"),["a1:48","a2:4","a3:4","d2","d3","d1"]);
    }
}
