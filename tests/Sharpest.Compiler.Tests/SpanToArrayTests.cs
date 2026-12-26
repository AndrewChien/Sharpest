using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanToArrayTests
{
    [Theory]
    [MemberData(nameof(SpanToArrayCases.All),MemberType=typeof(SpanToArrayCases))]
    public void Values_and_independent_ownership_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(SpanToArrayCases.Native),MemberType=typeof(SpanToArrayCases))]
    public async Task Native_copy_matches_values_and_cleanup(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Leaf[] a=new Leaf[0]; Span<Leaf> s=a; var b=s.ToArray(); return b.Length;","SHP3035")]
    [InlineData("Entry[] a=new Entry[0]; ReadOnlySpan<Entry> s=a; var b=s.ToArray(); return b.Length;","SHP3035")]
    [InlineData("string[] a=new string[0]; ReadOnlySpan<string> s=a; var b=s.ToArray(); return b.Length;","SHP3035")]
    [InlineData("int[] a={1}; var b=a.AsSpan().ToArray(1); return 0;","SHP3035")]
    [InlineData("int[] a={1}; var b=a.AsSpan().ToArray(value:1); return 0;","SHP3035")]
    [InlineData("int[] a={1}; ReadOnlySpan<int> s=a; a=new int[]{2}; var b=s.ToArray(); return b[0];","OWN2002")]
    [InlineData("int[] a={1}; Span<int> s=a; ref int r=ref s[0]; var b=s.ToArray(); return r+b[0];","OWN2002")]
    [InlineData("int[] a={1}; Span<int> s=a; var b=s.Slice(0); var c=s.ToArray(); return b[0]+c[0];","OWN2002")]
    public void Invalid_clones_and_borrow_conflicts_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(SpanToArrayCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_source_range_panics_before_copy(bool optimize)
    {
        var compilation=FrontendTests.Compile(SpanToArrayCases.Source("int[] a={1}; var b=a.AsSpan(2).ToArray(); return b.Length;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Fact]
    public void Copy_instruction_checks_definite_assignment_of_the_view_handle()
    {
        var location=new SourceLocation("copy.sp",1,1);
        var span=new Slot(0,"source",new SpanTypeSymbol(TypeSymbol.Int,true),location);
        var array=new Slot(1,"copy",new ArrayTypeSymbol(TypeSymbol.Int),location);
        var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        block.Instructions.Add(new LirSpanToArray(array,new(span,[]),location));
        var diagnostics=new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main,[span,array],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }
}
