using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ReusableFastenshteinTests
{
    internal static string LibraryText => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","ReusableLevenshtein.sp"));
    internal static string ApiText => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","ReusableApi.sp"));
    private static SourceFile Library => new("ReusableLevenshtein.sp",LibraryText);

    internal static string Literal(char[] chars) => "new char[]{"+string.Join(",",chars.Select(c=>"'\\u"+((int)c).ToString("x4")+"'"))+"}";

    private static string OwnerSource(string body) => LibraryText+"""

        struct Holder { public Fastenshtein.ReusableLevenshtein Value; }
        static class Program {
            static Fastenshtein.ReusableLevenshtein Pass(Fastenshtein.ReusableLevenshtein value) => value;
            static int Read(in Fastenshtein.ReusableLevenshtein value) => value.StoredLength();
            static Fastenshtein.ReusableLevenshtein Swap(ref Fastenshtein.ReusableLevenshtein value, ReadOnlySpan<char> text) {
                var old=value; value=Fastenshtein.ReusableLevenshtein.Create(text); return old;
            }
            public static int Main() { BODY }
        }
        """.Replace("BODY",body);

    public static IEnumerable<object[]> Owners()
    {
        yield return ["move-pass", "char[] a={'a'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); var e=Pass(d); return e.DistanceFrom(a)+Read(in e);", 1, new[]{"a1:2","a2:2","a3:4","d2","d3","d1"}];
        yield return ["overwrite", "char[] a={'a'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); d=Fastenshtein.ReusableLevenshtein.Create(a); return d.DistanceFrom(a);", 0, new[]{"a1:2","a2:2","a3:4","a4:2","a5:4","d2","d3","d4","d5","d1"}];
        yield return ["swap-restore", "char[] a={'a'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); var old=Swap(ref d,a); return old.DistanceFrom(a)+d.DistanceFrom(a);", 0, new[]{"a1:2","a2:2","a3:4","a4:2","a5:4","d2","d3","d4","d5","d1"}];
        yield return ["nested-move", "char[] a={'a'}; Holder h=new(){Value=Fastenshtein.ReusableLevenshtein.Create(a)}; var d=h.Value; return d.DistanceFrom(a);", 0, new[]{"a1:2","a2:2","a3:4","d2","d3","d1"}];
        yield return ["readonly-temporary", "char[] a={'a'}; return Fastenshtein.ReusableLevenshtein.Create(a).StoredLength();", 1, new[]{"a1:2","a2:2","a3:4","d2","d3","d1"}];
        yield return ["empty-overwrite", "char[] a=new char[0]; var d=Fastenshtein.ReusableLevenshtein.Create(a); d=Pass(d); return d.DistanceFrom(a)+Read(in d);", 0, Array.Empty<string>()];
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void Owned_state_moves_and_releases_without_a_heap_wrapper(string name,string body,int expected,string[] events)
    {
        _=name;
        var source=OwnerSource(body);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,InstanceMethodTests.AttributeSupport));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(events.Count(e=>e.StartsWith('a')),result.AllocationCount);
        Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_owned_state_moves_match(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var test in Owners())
        {
            var compilation=FrontendTests.Compile(OwnerSource((string)test[1]));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,test[0]+".exe"),optimize);
            var result=await ProcessRunner.RunAsync(build.ExecutablePath,[]);
            Assert.Equal((int)test[2],result.ExitCode);
            Assert.Empty(result.StandardError);
        }
    }

    [Theory]
    [InlineData("var d=Fastenshtein.ReusableLevenshtein.Create(new char[0]); var e=Pass(d); return d.StoredLength();","OWN2001")]
    [InlineData("Fastenshtein.ReusableLevenshtein d=default; return 0;","SHP3005")]
    [InlineData("Fastenshtein.ReusableLevenshtein d=new(); return 0;","SHP3007")]
    [InlineData("var d=Fastenshtein.ReusableLevenshtein.Create(new char[0]); var e=Pass(d); var f=Pass(d); return 0;","OWN2001")]
    public void Invalid_owned_state_is_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(OwnerSource(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Readonly_borrow_cannot_mutate_reusable_row()
    {
        var source=OwnerSource("return 0;").Replace("=> value.StoredLength();","=> value.DistanceFrom(new char[0]);");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3006");
    }

    [Fact]
    public void Reused_row_matches_upstream_for_changing_queries_and_unpaired_code_units()
    {
        foreach(var (a,b) in FastenshteinProbe.Inputs().Take(196))
        {
            var original=new Fastenshtein.Levenshtein(new string(a));
            int expected=Fastenshtein.Levenshtein.Distance(new string(a),new string(b));
            Assert.Equal(a.Length,original.StoredLength);
            for(int i=0;i<3;i++)
            {
                Assert.Equal(expected,original.DistanceFrom(new string(b)));
                Assert.Equal(0,original.DistanceFrom(new string(a)));
                Assert.Equal(a.Length,original.DistanceFrom(""));
            }
            var source="static class Program { static int Main() { char[] a="+Literal(a)+",b="+Literal(b)+
                "; return ReusableApi.Check(a,b,"+expected+",3); } }";
            var compilation=Compilation.Create(Library,new("Api.sp",ApiText),new("program.sp",source));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var result=compilation.InterpretWithResources();
            Assert.Equal(0,result.ExitCode);
            int allocations=(a.Length>0?3:0)+(b.Length>0?1:0);
            Assert.Equal(allocations,result.AllocationCount);
            Assert.Equal(allocations,result.DropCount);
            Assert.Equal(8*a.Length+2*b.Length,result.TotalAllocatedPayloadBytes);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_reuse_matches_upstream_with_readonly_foreign_inputs(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(Library,new("Api.sp",ApiText));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"reuse.dll"),[new("check","ReusableApi.Check")],optimize);
        var handle=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var check=Marshal.GetDelegateForFunctionPointer<Check>(NativeLibrary.GetExport(handle,"check"));
            foreach(var (a,b) in FastenshteinProbe.Inputs().Take(4096))
            {
                var beforeA=(char[])a.Clone(); var beforeB=(char[])b.Clone();
                int expected=new Fastenshtein.Levenshtein(new string(a)).DistanceFrom(new string(b));
                var result=FastenshteinProbe.Invoke((p,n,q,m)=>check(p,n,q,m,expected,3),a,b);
                Assert.Equal(0,result);
                Assert.Equal(beforeA,a); Assert.Equal(beforeB,b);
            }
            Assert.Equal(2,check(0,0,0,0,1,1)); // A wrong expected value must fail.
        }
        finally { NativeLibrary.Free(handle); }
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        var cases=new (string Body,string[] Events)[] {
            ("char[] a=new char[0]; var d=Fastenshtein.ReusableLevenshtein.Create(a); for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=0) return 1; } return d.StoredLength();",[]),
            ("char[] a={'a','b','c'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); a[0]='x'; for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=1) return 1; } return d.StoredLength();",["a1:6","a2:6","a3:12","d2","d3","d1"]),
            ("char[] a={'a','b','c'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); var e=Fastenshtein.ReusableLevenshtein.Create(a); for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=0 || e.DistanceFrom(a)!=0) return 1; } return 0;",["a1:6","a2:6","a3:12","a4:6","a5:12","d4","d5","d2","d3","d1"])
        };
        foreach(var item in cases)
            yield return (LibraryText+"\npublic static class Program { public static int Main() { "+item.Body+" } }",item.Events);
        foreach(var item in Owners())
            yield return (OwnerSource((string)item[1]),(string[])item[3]);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Check(nint stored,int storedLength,nint query,int queryLength,int expected,int rounds);
}
