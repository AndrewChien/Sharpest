using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RefLocalTests
{
    [Theory]
    [InlineData("int n=1; ref int r=ref n; n=2; return r;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; int x=n; return r+x;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; ref int s=ref n; return r+s;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; ref int s=ref r; r=2; return s;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; ref int s=ref r; SetInt(ref r,2); return s;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; ref readonly int s=ref r; r=2; return s;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref n; ref int s=ref r; ref int t=ref r; return s+t;", "OWN2002")]
    [InlineData("int n=1; ref readonly int r=ref n; n=2; return r;", "OWN2002")]
    [InlineData("int n=1; ref readonly int r=ref n; r=2; return n;", "SHP3006")]
    [InlineData("int n=1; ref readonly int r=ref n; r++; return n;", "SHP3006")]
    [InlineData("int n=1; ref readonly int r=ref n; ref int s=ref r; return s;", "SHP3006")]
    [InlineData("Node n=MakeNode(1); ref readonly Node r=ref n; Node p=r; return p.Value;", "OWN2003")]
    [InlineData("Owner o=MakeOwner(1); ref readonly Owner r=ref o; Node p=r.Child; return p.Value;", "OWN2003")]
    [InlineData("Box b=MakeBox(1); ref int r=ref b.Value.Child.Value; b=MakeBox(2); return r;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); ref int r=ref b.Value.Child.Value; b.Value=MakeOwner(2); return r;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); ref Node r=ref b.Value.Child; Node p=b.Value.Child; return r.Value;", "OWN2002")]
    [InlineData("Node n=MakeNode(1); ref Node r=ref n; Node p=r; return r.Value;", "OWN2001")]
    [InlineData("Node n=MakeNode(1); ref Node r=ref n; if(Choose()) { Node p=r; } return r.Value;", "OWN2001")]
    [InlineData("int n=1; ref int r=ref n; while(Choose()) { int x=r; n=2; } return 0;", "OWN2002")]
    [InlineData("int n; ref int r=ref n; return 0;", "SHP2001")]
    [InlineData("Coord c; c.Y=1; ref int r=ref c.X; return 0;", "SHP2001")]
    [InlineData("ref int r=ref MakeNode(1).Value; return r;", "SHP3008")]
    [InlineData("int n=1; ref int r=n; return 0;", "SHP3008")]
    [InlineData("int n=1; ref bool r=ref n; return 0;", "SHP1004")]
    [InlineData("int n=1,m=2; ref int r=ref n; r=ref m; return r;", "SHP0002")]
    [InlineData("int n=1; ref int r=ref n; { int r=2; } return 0;", "SHP1003")]
    [InlineData("int n=1,m=2; ref var a=ref n,b=ref m; return a+b;", "SHP1004")]
    public void Invalid_aliases_are_rejected_at_source(string body, string code)
    {
        var compilation = FrontendTests.Compile(RefLocalCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code && d.Location.Line > 1);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Node n=MakeNode(1); ref Node r=ref n; r=MakeNode(7); return n.Value;", new[] { "allocate:Node#1", "allocate:Node#2", "drop:Node#1", "drop:Node#2" })]
    [InlineData("Node n=MakeNode(7); { ref Node r=ref n; int x=r.Value; } return n.Value;", new[] { "allocate:Node#1", "drop:Node#1" })]
    [InlineData("Node n=MakeNode(7); ref Node r=ref n; Node p=r; r=MakeNode(8); return n.Value+p.Value;", new[] { "allocate:Node#1", "allocate:Node#2", "drop:Node#1", "drop:Node#2" })]
    public void Aliases_preserve_object_identity_and_do_not_own_resources(string body, string[] events)
    {
        var compilation = FrontendTests.Compile(RefLocalCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(events, compilation.InterpretWithResources().Events);
    }

    [WindowsTheory]
    [InlineData("Node n=MakeNode(1); ref Node r=ref n; r=MakeNode(7); return n.Value;")]
    [InlineData("Owner o=MakeOwner(1); ref Owner r=ref o; r=MakeOwner(7); return o.Child.Value+o.Tag;")]
    [InlineData("Box b=MakeBox(1); ref Owner r=ref b.Value; ref Node s=ref r.Child; s=MakeNode(7); return b.Value.Child.Value;")]
    public void Ref_locals_do_not_force_heap_or_stack_storage(string body)
    {
        var compilation = FrontendTests.Compile(RefLocalCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "refs.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "refs.obj"), true, compilation.Lir!.Types, path);
        var ir = File.ReadAllText(path);
        Assert.DoesNotContain("@HeapAlloc", ir);
        Assert.DoesNotContain("@HeapFree", ir);
        Assert.DoesNotContain("alloca", ir);
    }
}
