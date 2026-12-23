using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TwoPhaseBorrowTests
{
    [Theory]
    [InlineData("int x=1; Set(ref x,x=3); return 0;")]
    [InlineData("int x=1; Set(ref x,++x); return 0;")]
    [InlineData("int x=1; Set(ref x,Set(ref x,2)); return 0;")]
    [InlineData("int x=1; SetTwo(ref x,ref x,1); return 0;")]
    [InlineData("int x=1; return Overlap(ref x,in x);")]
    [InlineData("int x=1; return ReadAndChange(in x,ref x);")]
    [InlineData("Point p=new(); PointAndField(ref p,ref p.X); return 0;")]
    [InlineData("Node n=Make(1); Replace(ref n,Take(n)); return 0;")]
    [InlineData("Node n=Make(1); Set(ref n.Value,Take(n)); return 0;")]
    [InlineData("Node n=Make(1); Set(ref n.Value,(n=Make(2)).Value); return 0;")]
    [InlineData("Node n=Make(1); Replace(ref n,ReadAndChange(in n.Value,ref n.Value)); return 0;")]
    [InlineData("Owner o=MakeOwner(1); ReplaceOwner(ref o,TakeLeaf(o.Child)); return 0;")]
    [InlineData("Owner o=MakeOwner(1); ReplaceLeaf(ref o.Child,TakeLeaf(o.Child)); return 0;")]
    [InlineData("Owner o=MakeOwner(1); Set(ref o.Child.Value,TakeLeaf(o.Child)); return 0;")]
    [InlineData("Owner o=MakeOwner(1); Set(ref o.Child.Value,(o=MakeOwner(2)).Tag); return 0;")]
    [InlineData("Container c=MakeContainer(1); Set(ref c.Value.Child.Value,TakeLeaf(c.Value.Child)); return 0;")]
    [InlineData("Node n=Make(1); Replace(ref n,n.Value>0 ? Take(n) : 0); return 0;")]
    [InlineData("bool b=true; SetBool(ref b,b && (b=false)); return 0;")]
    public void Reserved_locations_reject_overlapping_mutation_moves_and_call_aliases(string body)
    {
        var compilation = FrontendTests.Compile(TwoPhaseBorrowCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "OWN2002");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ref_reservation_still_requires_a_complete_value()
    {
        var compilation = FrontendTests.Compile(TwoPhaseBorrowCases.Source(
            "Owner o; o.Child=MakeLeaf(1); ReplaceOwner(ref o,ReadLeaf(in o.Child)); return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP2001");
    }

    [Theory]
    [InlineData("Node n=Make(2); Replace(ref n,n.Value+1); return n.Value;",
        new[] { "allocate:Node#1", "allocate:Node#2", "drop:Node#1", "drop:Node#2" })]
    [InlineData("Node n=Make(2); Replace(ref n,Read(Make(n.Value+1))); return n.Value;",
        new[] { "allocate:Node#1", "allocate:Node#2", "allocate:Node#3", "drop:Node#1", "drop:Node#2", "drop:Node#3" })]
    public void Snapshots_finish_before_replacement_and_temporaries_live_to_expression_end(string body, string[] events)
    {
        var compilation = FrontendTests.Compile(TwoPhaseBorrowCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(3, result.ExitCode);
        Assert.Equal(events, result.Events);
    }
}
