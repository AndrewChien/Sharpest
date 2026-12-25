using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ReusableFastenshteinTests
{
    internal static string LibraryText => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","ReusableLevenshtein.sp"));
    internal static string ApiText => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","ReusableApi.sp"));
    private static SourceFile Library => new("ReusableLevenshtein.sp",LibraryText);

    internal static string Literal(char[] chars) => "new char[]{"+string.Join(",",chars.Select(c=>"'\\u"+((int)c).ToString("x4")+"'"))+"}";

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
            int allocations=1+(a.Length>0?3:0)+(b.Length>0?1:0);
            Assert.Equal(allocations,result.AllocationCount);
            Assert.Equal(allocations,result.DropCount);
            Assert.Equal(32+8*a.Length+2*b.Length,result.TotalAllocatedPayloadBytes);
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
            ("char[] a=new char[0]; var d=Fastenshtein.ReusableLevenshtein.Create(a); for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=0) return 1; } return d.StoredLength();",["a1:32","d1"]),
            ("char[] a={'a','b','c'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); a[0]='x'; for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=1) return 1; } return d.StoredLength();",["a1:6","a2:6","a3:12","a4:32","d2","d3","d4","d1"]),
            ("char[] a={'a','b','c'}; var d=Fastenshtein.ReusableLevenshtein.Create(a); var e=Fastenshtein.ReusableLevenshtein.Create(a); for(int i=0;i<100;i++) { if(d.DistanceFrom(a)!=0 || e.DistanceFrom(a)!=0) return 1; } return 0;",["a1:6","a2:6","a3:12","a4:32","a5:6","a6:12","a7:32","d5","d6","d7","d2","d3","d4","d1"])
        };
        foreach(var item in cases)
            yield return (LibraryText+"\npublic static class Program { public static int Main() { "+item.Body+" } }",item.Events);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Check(nint stored,int storedLength,nint query,int queryLength,int expected,int rounds);
}
