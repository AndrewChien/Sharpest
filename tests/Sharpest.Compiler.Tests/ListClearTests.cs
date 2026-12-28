using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListClearTests
{
    internal static string Source(string body,string methods="")=>ListCases.Source(body)
        .Replace("public static int Main()",methods+"\npublic static int Main()");
    private static object[] Case(string name,string body,int expected,int allocations,string methods="")=>
        [name,Source(body,methods),expected,allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("empty","List<int> a=new();a.Clear();return a.Count+a.Capacity;",0,0);
        yield return Case("reserved-empty","List<int> a=new(7);a.Clear();return a.Count+a.Capacity;",7,1);
        yield return Case("copy-prefix","List<int> a=new(7);a.Add(3);a.Add(5);a.Clear();return a.Count+a.Capacity;",7,1);
        yield return Case("copy-refill","List<int> a=new(2);a.Add(3);a.Add(5);a.Clear();a.Add(7);return a.Count+a.Capacity+a[0];",10,1);
        yield return Case("repeated-empty","List<Leaf> a=Build(1);a.Clear();a.Clear();return a.Count+a.Capacity;",1,2);
        yield return Case("owned-refill","List<Leaf> a=Build(2);a.Clear();a.Add(Make(7));return a[0].Value+a.Count+a.Capacity;",10,4);
        yield return Case("owned-struct","List<Entry> a=new(3);a.Add(MakeEntry(1));a.Clear();a.Add(MakeEntry(7));return a[0].Right.Value+a.Capacity;",11,5);
        yield return Case("owned-tree","Tree t=new(){Value=1,Children=new(3)};t.Children.Add(new(){Value=7,Children=new()});t.Children.Clear();return t.Children.Count+t.Value;",1,3);
        yield return Case("copy-struct","List<Point> a=new(2);a.Add(new(){X=3,Y=5});a.Clear();a.Add(new(){X=7,Y=11});return a[0].X+a[0].Y;",18,1);
        yield return Case("bool","List<bool> a=new(2);a.Add(true);a.Clear();a.Add(false);return a.Count==1&&!a[0]?7:0;",7,1);
        yield return Case("byte","List<byte> a=new(2);a.Add((byte)255);a.Clear();a.Add((byte)128);return a[0];",128,1);
        yield return Case("char","List<char> a=new(2);a.Add((char)65535);a.Clear();a.Add((char)256);return a[0];",256,1);
        yield return Case("last-use","List<Leaf> a=Build(1);ref int item=ref a[0].Value;int n=item;a.Clear();return n+a.Count;",1,2);
        yield return Case("field","Shelf h=new(){Values=Build(2)};h.Values.Clear();return h.Values.Count+h.Values.Capacity;",2,4);
        yield return Case("struct-field","Holder h=new(){Values=Build(2),Tag=7};h.Values.Clear();return h.Values.Count+h.Tag;",7,3);
        yield return Case("ref-call","List<Leaf> a=Build(2);Reset(ref a);a.Add(Make(7));return a[0].Value;",7,4,methods:"static void Reset(ref List<Leaf> a){a.Clear();}");
        yield return Case("generic","List<int> a=new(2);a.Add(3);Reset(ref a);a.Add(7);return a[0]+a.Capacity;",9,1,methods:"static void Reset<T>(ref List<T> a) where T:unmanaged{a.Clear();}");
        yield return Case("receiver-once","List<Leaf> a=Build(2);int calls=0;Get(ref a,ref calls).Clear();return calls+a.Count;",1,3,methods:"static ref List<Leaf> Get(ref List<Leaf> a,ref int calls){calls++;return ref a;}");
        yield return Case("temporary","Build(2).Clear();return 7;",7,3);
        yield return Case("move-after","List<Leaf> a=Build(2);a.Clear();List<Leaf> b=a;b.Add(Make(7));return b[0].Value;",7,4);
        yield return Case("early-return","List<Leaf> a=Build(2);a.Clear();if(a.Count==0)return a.Capacity;return 0;",2,3);
        yield return Case("repeated-batches","List<Leaf> a=new(2);int sum=0;for(int i=0;i<3;i++){a.Add(Make(i));a.Add(Make(i+1));sum+=Sum(in a);a.Clear();}return sum+a.Count;",9,7);
        yield return Case("reserve-after","List<int> a=new(1);a.Add(7);a.Clear();a.EnsureCapacity(7);a.Add(11);return a[0]+a.Capacity;",18,1);
        yield return ["zero-sized",Source("List<Empty> a=new(7);a.Add(new());a.Clear();a.Add(new());return a.Count+a.Capacity;").Replace("public class Leaf","public struct Empty{}public class Leaf"),8,0];
        yield return ["user-method",Source("Faux value=new();value.Clear();return value.Value;").Replace("public class Leaf","public struct Faux{public int Value;public void Clear(){Value=7;}}public class Leaf"),7,0];
        yield return Case("generic-owned","List<Leaf> a=Build(2);Reset(ref a);return a.Count+a.Capacity;",2,3,methods:"static void Reset<T>(ref List<T> a){a.Clear();}");
        yield return Case("dynamic-string","string x=\"left\";string y=\"right\";List<string> a=new(3);a.Add(x+y);a.Clear();a.Add(\"z\");return a[0]==\"z\"?a.Capacity+1:0;",4,2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Clear_and_refill_match_csharp_without_replacing_storage(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_clear_and_refill_preserve_values_and_capacity(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("List<int> a=new();a.Clear(1);return 0;","","SHP3015")]
    [InlineData("List<int> a=new();a.Clear(capacity:1);return 0;","","SHP3015")]
    [InlineData("List<int> a; a.Clear();return 0;","","SHP2001")]
    [InlineData("List<int> a=new();List<int> b=a;a.Clear();return b.Count;","","OWN2001")]
    [InlineData("List<int> a=new();ref readonly List<int> b=ref a;b.Clear();return 0;","","SHP3006")]
    [InlineData("return 0;","static void Bad(in List<int> a){a.Clear();}","SHP3006")]
    [InlineData("List<Leaf> a=Build(1);ref Leaf item=ref a[0];a.Clear();return item.Value;","","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);ref readonly Leaf item=ref a[0];a.Clear();return item.Value;","","OWN2002")]
    [InlineData("List<int> a=new(2);a.Add(7);var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);a.Clear();return view[0];","","OWN2002")]
    [InlineData("List<Leaf> a=Build(1);a.Add(Reset(ref a));return 0;","static Leaf Reset(ref List<Leaf> a){a.Clear();return Make(7);}","OWN2002")]
    [InlineData("List<int> a=new();return a.Clear();","","SHP1004")]
    public void Invalid_calls_and_live_element_borrows_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Removed_prefix_is_not_readable(bool optimize)
    {
        var c=FrontendTests.Compile(Source("List<int> a=new(2);a.Add(7);a.Clear();return a[0];"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData(true,false,1,48,48)] [InlineData(false,false,4,192,48)]
    [InlineData(true,true,49,288,144)] [InlineData(false,true,52,576,144)]
    public void Reusing_four_batches_retains_one_buffer(bool reuse,bool owned,int allocations,long bytes,long peak)
    {
        var declaration="List<"+(owned?"Leaf":"int")+"> a=new(12);";
        var body=(reuse?declaration:"")+"int sum=0;for(int r=0;r<4;r++){"+(!reuse?declaration:"")+
            "for(int i=0;i<12;i++)a.Add("+(owned?"Make(i)":"i")+");foreach(var v in a)sum+="+(owned?"v.Value":"v")+";"+(reuse?"a.Clear();":"")+"}return sum;";
        var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(264,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        Assert.Equal(bytes,result.TotalAllocatedPayloadBytes);Assert.Equal(peak,result.PeakLivePayloadBytes);Assert.Equal(0,result.ReallocationCount);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Clear_releases_only_active_variant_payloads(bool optimize)
    {
        var source=VariantCases.Source("List<Option<Leaf>> a=new(3);a.Add(Option<Leaf>.Some(New(7)));a.Add(Option<Leaf>.None);a.Clear();a.Add(Option<Leaf>.Some(New(11)));int n=a[0].IsSome?7:0;a.Clear();return n;");
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);Assert.Equal(3,result.AllocationCount);Assert.Equal(3,result.DropCount);
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"variants.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(VariantCases.Source("List<Option<Leaf>> a=new(3);a.Add(Option<Leaf>.Some(New(7)));a.Add(Option<Leaf>.None);a.Clear();a.Add(Option<Leaf>.Some(New(11)));a.Clear();return 7;"),["a1:24","a2:4","d2","a3:4","d3","d1"]);
        yield return(Source("string x=\"left\";string y=\"right\";List<string> a=new(3);a.Add(x+y);a.Clear();a.Add(\"z\");a.Clear();return 7;"),["a1:48","a2:9","d2","d1"]);
        yield return(Source("List<Leaf> a=new(2);for(int r=0;r<2;r++){a.Add(Make(1));a.Add(Make(2));a.Clear();}return 7;"),["a1:16","a2:4","a3:4","d2","d3","a4:4","a5:4","d4","d5","d1"]);
        yield return(Source("for(int r=0;r<2;r++){List<Leaf> a=new(2);a.Add(Make(1));a.Add(Make(2));}return 7;"),["a1:16","a2:4","a3:4","d2","d3","d1","a4:16","a5:4","a6:4","d5","d6","d4"]);
        yield return(Source("List<int> a=new();a.Clear();return 7;"),[]);
        yield return(Source("List<int> a=new(7);a.Add(3);a.Add(5);a.Clear();a.Add(7);return 7;"),["a1:28","d1"]);
        yield return(Source("List<Leaf> a=Build(2);a.Clear();a.Add(Make(7));a.Clear();a.Clear();return 7;"),["a1:16","a2:4","a3:4","d2","d3","a4:4","d4","d1"]);
        yield return(Source("List<Entry> a=new(3);a.Add(MakeEntry(1));a.Clear();a.Add(MakeEntry(7));return 7;"),["a1:72","a2:4","a3:4","d2","d3","a4:4","a5:4","d4","d5","d1"]);
        yield return(Source("List<Leaf> a=Build(2);a.Clear();if(a.Count==0)return 7;return 0;"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
        yield return(Source("Build(2).Clear();return 7;"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
        yield return(Source("List<int> a=new(1);a.Add(7);a.Clear();a.EnsureCapacity(7);a.Add(11);return 7;"),["a1:4","r1:28","d1"]);
        yield return(Source("List<int> a=new(12);for(int r=0;r<4;r++){for(int i=0;i<12;i++)a.Add(i);a.Clear();}return 7;"),["a1:48","d1"]);
        yield return(Source("for(int r=0;r<4;r++){List<int> a=new(12);for(int i=0;i<12;i++)a.Add(i);}return 7;"),["a1:48","d1","a2:48","d2","a3:48","d3","a4:48","d4"]);
        yield return(Source("List<Empty> a=new(7);a.Add(new());a.Clear();a.Add(new());return 7;").Replace("public class Leaf","public struct Empty{}public class Leaf"),[]);
    }
}