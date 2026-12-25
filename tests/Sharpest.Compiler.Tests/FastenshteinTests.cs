using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FastenshteinTests
{
    private static SourceFile Library => new("StaticLevenshtein.sp",File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory,"TestInputs","StaticLevenshtein.sp")));

    [Fact]
    public void Original_upstream_static_module_passes_UTF16_corpus()
    {
        var report=FastenshteinProbe.Validate((a,n,b,m)=>Fastenshtein.Levenshtein.Distance(
            n==0?"":System.Runtime.InteropServices.Marshal.PtrToStringUni(a,n)!,
            m==0?"":System.Runtime.InteropServices.Marshal.PtrToStringUni(b,m)!),"CSharp");
        Assert.Equal(262864,report.Inputs);
    }

    [Fact]
    public void Migrated_body_preserves_Hir_results_and_exact_temporary_buffer_requests()
    {
        foreach(var (a,b) in FastenshteinProbe.Inputs().Take(196))
        {
            string Literal(char[] chars)=>"new char[]{"+string.Join(",",chars.Select(c=>"'\\u"+((int)c).ToString("x4")+"'"))+"}";
            int expected=Fastenshtein.Levenshtein.Distance(new string(a),new string(b));
            string source=$"static class Program {{ static int Main() {{ char[] a={Literal(a)},b={Literal(b)}; return Fastenshtein.Levenshtein.Distance(a,b); }} }}";
            var compilation=Compilation.Create([Library,new("program.sp",source)]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var result=compilation.InterpretWithResources();
            Assert.Equal(expected,result.ExitCode);
            Assert.Equal((a.Length>0?1:0)+(b.Length>0?2:0),result.AllocationCount);
            Assert.Equal(result.AllocationCount,result.DropCount);
            Assert.Equal(2*a.Length+6*b.Length,result.TotalAllocatedPayloadBytes);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_module_matches_original_with_foreign_UTF16_buffers(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(Library);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"fastenshtein.dll"),
            [new("distance","Fastenshtein.Levenshtein.Distance")],optimize);
        Assert.Equal(262864,FastenshteinProbe.Run(build.LibraryPath,optimize?"SharpestO2":"SharpestO0").Inputs);
        Assert.Equal(64,FastenshteinProbe.Guards(build.LibraryPath).Count);
        Assert.Equal(20,FastenshteinProbe.Aliases(build.LibraryPath).Count);
    }
}
