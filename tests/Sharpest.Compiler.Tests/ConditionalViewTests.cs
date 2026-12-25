using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalViewTests
{
    [Theory]
    [MemberData(nameof(ConditionalViewCases.All), MemberType = typeof(ConditionalViewCases))]
    public void Conditional_views_agree_with_actual_CSharp(string name,string source,int expected,int allocations)
    {
        _=name;
        _=allocations;
        // C# 13 reads the .NET 10 Span enumerator metadata. Its Release optimizer
        // emits invalid IL for constant mixed Span/ReadOnlySpan choices on this
        // toolchain; use the Debug value oracle, with native dev/release tested separately.
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,
            languageVersion: Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13,
            optimizationLevel: Microsoft.CodeAnalysis.OptimizationLevel.Debug));
    }

    [Theory]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan():b.AsSpan(); a[0]++; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=false?a.AsSpan():b.AsSpan(); b=Make(11); return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan():b.AsSpan(); int[] c=b; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); Span<int> p=a; Span<int> q=b; var s=false?p:q; p[0]++; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); Span<int> p=a; Span<int> q=b; var s=true?p:q; q[0]++; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan():b.AsSpan(); for(int i=0;i<2;i++) { b[0]++; int n=s[0]; } return 0;", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b; Span<int> s=true?a:b; return s[0];", "SHP2001")]
    [InlineData("int[] a=Make(1); var s=true?a.AsSpan():new int[2].AsSpan(); return s[0];", "SHP3013")]
    [InlineData("int[] a=Make(1); var s=false?new int[2].AsSpan():a.AsSpan(); return s[0];", "SHP3013")]
    [InlineData("int[] a=Make(1); Span<int> p=a; ReadOnlySpan<int> q=a; var s=true?p:q; s[0]++; return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> p=a; Span<int> q=a; var s=false?p:q; s[0]++; return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ReadOnlySpan<int> p=a; Span<int> s=true?p:p; return s.Length;", "SHP1004")]
    [InlineData("int[] a=Make(1); byte[] b=new byte[2]; var s=true?a.AsSpan():b.AsSpan(); return s.Length;", "SHP1004")]
    [InlineData("Node[] a=new[] { new Node { Value=1 } }; Node[] b=new[] { new Node { Value=7 } }; var s=false?a.AsSpan():b.AsSpan(); Node n=s[0]; return n.Value;", "SHP3014")]
    [InlineData("List<int> a=new(); a.Add(1); List<int> b=new(); b.Add(7); var s=true?System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a):System.Runtime.InteropServices.CollectionsMarshal.AsSpan(b); b.Add(11); return s[0];", "OWN2002")]
    public void All_candidates_preserve_lifetimes_permissions_and_initialization(string body,string code)
    {
        var compilation=FrontendTests.Compile(ConditionalViewCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Span<int> Bad(Span<int> input,bool choose) { int[] local=Make(7); return choose?input:local; }")]
    [InlineData("static Span<int> Bad(Span<int> input,bool choose) { int[] local=Make(7); var s=choose?local:input; return s; }")]
    [InlineData("static ReadOnlySpan<int> Bad(ReadOnlySpan<int> input,bool choose) { int[] local=Make(7); return choose?input:local; }")]
    public void One_valid_arm_cannot_hide_a_local_escape(string declaration)
    {
        var compilation=FrontendTests.Compile(ConditionalViewCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3010");
    }

    [Fact]
    public void Hand_written_resource_order_matches_independent_Hir_execution()
    {
        foreach(var test in ConditionalViewCases.ResourceTraces())
        {
            var compilation=FrontendTests.Compile(test.Source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var result=compilation.InterpretWithResources();
            var order=result.Events.Select(e=>(e.StartsWith("allocate:")?"a":"d")+e[(e.LastIndexOf('#')+1)..]);
            Assert.True(test.Events.Select(e=>e.Split(':')[0]).SequenceEqual(order),test.Source+"\n"+string.Join(",",order));
            Assert.Equal(test.Events.Where(e=>e.StartsWith('a')).Sum(e=>long.Parse(e.Split(':')[1])),result.TotalAllocatedPayloadBytes);
        }
    }

    [Fact]
    public void View_return_contracts_preserve_all_parameter_and_field_sources()
    {
        var compilation=FrontendTests.Compile(ConditionalViewCases.Source("return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        foreach(var name in new[] { "Select","Recursive" })
            Assert.Equal([0,1],compilation.Hir!.Functions.Single(f=>f.Symbol.Name==name).Symbol.BorrowReturnSources.Select(s=>s.ParameterIndex));
        var fields=compilation.Hir!.Functions.Single(f=>f.Symbol.Name=="Fields").Symbol.BorrowReturnSources;
        Assert.Equal(["Left","Right"],fields.Select(s=>Assert.Single(s.Fields).Name));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Selected_invalid_slice_panics_before_memory_access(bool optimize)
    {
        var compilation=FrontendTests.Compile(ConditionalViewCases.Source("int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan(99):b.AsSpan(); return s.Length;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}
