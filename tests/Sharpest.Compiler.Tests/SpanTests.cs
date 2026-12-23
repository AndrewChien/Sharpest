using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanTests
{
    [Theory]
    [InlineData("int[] a=Make(1); Span<int> s=a; a=Make(7); return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; int[] b=a; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; a[0]=7; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; Span<int> t=a; return s[0]+t[1];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; Span<int> t=s; return s[0]+t[1];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; var t=s.Slice(0,1); var u=s.Slice(1,1); return t[0]+u[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=a; a[0]=7; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=a; s[0]=7; return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=a; ref int r=ref s[0]; return r;", "SHP3006")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=a; Span<int> t=s; return t.Length;", "SHP1004")]
    [InlineData("Span<int> s=new int[3]; return s[0];", "SHP3013")]
    [InlineData("var s=new Span<int>(new int[3]); return s[0];", "SHP3013")]
    [InlineData("int[] a=Make(1); Span<int> s=a; s=a; return s[0];", "SHP3013")]
    [InlineData("Span<int> s; return 0;", "SHP3013")]
    [InlineData("int[] a=Make(1); Span<int> s=a; ref Span<int> t=ref s; return 0;", "SHP3013")]
    [InlineData("int[] a=Make(1); Span<int> s=a.AsSpan(true); return 0;", "SHP1004")]
    [InlineData("int[] a=Make(1); Span<int> s=new Span<int>(a,0); return 0;", "SHP3013")]
    [InlineData("int[] a=Make(1); Span<int> s=a; var t=true ? s : s; return 0;", "SHP3013")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=a; var t=s.Slice(1); int x=s[0]; a=Make(7); return x+t[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; ref int r=ref s[0]; s[1]=7; return r;", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; var t=Tail(s); Fill(s); return t[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); var s=Borrow(ref a); a=Make(7); return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> s=ReadArray(in a); a[0]=7; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); Span<int> s=a; var t=s.Slice(Replace(ref a)); return t.Length;", "OWN2002")]
    public void Invalid_view_permissions_and_sources_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(SpanCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Span<int> Bad() { int[] a=Make(1); return a; }", "SHP3010")]
    [InlineData("static Span<int> Bad(int[] a) => a;", "SHP3010")]
    [InlineData("static Span<int> Bad(Span<int> a,Span<int> b) => a;", "SHP3010")]
    [InlineData("static Span<int> Bad(in int[] a) => a;", "SHP3006")]
    [InlineData("static void Bad(in Span<int> s) { }", "SHP3013")]
    [InlineData("static void Bad(ref Span<int> s) { }", "SHP3013")]
    [InlineData("static void Bad(ReadOnlySpan<int> s) { Fill(s); }", "SHP1004")]
    public void Invalid_view_function_contracts_are_rejected(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(SpanCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Views_cannot_be_stored_in_ordinary_owning_aggregates()
    {
        var compilation=FrontendTests.Compile("using System; struct Bad { public Span<int> Field; } static class Program { static int Main() => 0; }");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3013");
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach (var suffix in new[] { "Slice(-1)","Slice(4)","Slice(1,-1)","Slice(2,2)","Slice(2147483647,2147483647)" })
            foreach (var optimize in new[] { false,true })
                yield return ["int[] a=Make(1); Span<int> s=a; return s."+suffix+".Length;",optimize];
        foreach (var body in new[] {
            "int[] a=Make(1); Span<int> s=a.AsSpan(1,1); return s[1];",
            "int[] a=Make(1); ReadOnlySpan<int> s=a.AsSpan(3,0); return s[0];" })
            foreach (var optimize in new[] { false,true }) yield return [body,optimize];
    }

    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Invalid_view_ranges_and_indices_panic_before_memory_access(string body,bool optimize)
    {
        var compilation=FrontendTests.Compile(SpanCases.Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}
