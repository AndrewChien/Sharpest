using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MultiSourceBorrowTests
{
    [Theory]
    [InlineData("int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); a++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref Select(ref a,ref b,true); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); int n=a; return r+n;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref Select(ref p,ref q,false); p++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref Select(ref p,ref q,true); q++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; int c=11; ref int r=ref Select(ref Select(ref a,ref b,false),ref c,true); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; int c=11; ref int r=ref Select(ref Select(ref a,ref b,false),ref c,true); c++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref One(ref Select(ref a,ref b,true)); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); while(a<5) { a++; } return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); for(int i=0;i<3;i++) { int x=r; b++; } return 0;", "OWN2002")]
    [InlineData("Pair p=new() { X=1,Y=7 }; ref int r=ref Field(ref p,false); p.X++; return r;", "OWN2002")]
    [InlineData("Pair p=new() { X=1,Y=7 }; ref int r=ref Field(ref p,true); p.Y++; return r;", "OWN2002")]
    [InlineData("int n=1; return Select(ref n,ref n,true);", "OWN2002")]
    [InlineData("int a=1; int b=7; return Select(ref Select(ref a,ref b,true),ref b,false);", "OWN2002")]
    [InlineData("int a=1; int b=7; Add(ref Select(ref a,ref b,false),a+b); return a+b;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref readonly int r=ref Frozen(in a,in b,true); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref Frozen(in a,in b,true); return r;", "SHP3006")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref readonly Node r=ref FrozenNodes(in a,in b,true); r.Value=9; return 0;", "SHP3006")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref readonly Node r=ref FrozenNodes(in a,in b,true); Node c=r; return c.Value;", "OWN2003")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Nodes(ref a,ref b,false); Node c=a; return r.Value;", "OWN2002")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Nodes(ref a,ref b,true); Node c=b; return r.Value;", "OWN2002")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node c=Nodes(ref a,ref b,false); return a.Value+c.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node c=Nodes(ref a,ref b,true); return b.Value+c.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Nodes(ref a,ref b,true); Node c=r; r=Make(11); return a.Value+b.Value+c.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); return FrozenNodes(in a,Make(7),true).Value;", "SHP3010")]
    [InlineData("Node a=Make(1); return FrozenNodes(Make(7),in a,false).Value;", "SHP3010")]
    [InlineData("int a=1; int b; return Select(ref a,ref b,true);", "SHP2001")]
    [InlineData("int a; int b=7; return Select(ref a,ref b,false);", "SHP2001")]
    [InlineData("int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=Views(a,b,true); b[0]++; return r[0];", "OWN2002")]
    [InlineData("int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=Views(a,b,false); a[0]++; return r[0];", "OWN2002")]
    [InlineData("int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=Views(a,b,true); b=new[] { 11,12 }; return r[0];", "OWN2002")]
    [InlineData("int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=ReadViews(a,b,true); r[0]++; return 0;", "SHP3006")]
    [InlineData("int[] a=new[] { 1,2 }; var r=Views(a,new[] { 7,8 },true); return r[0];", "SHP3010")]
    [InlineData("int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=Views(a,b,false); var s=r.Slice(0,1); a[0]++; return s[0];", "OWN2002")]
    [InlineData("Node[] a=new[] { Make(1) }; Node[] b=new[] { Make(7) }; var r=OwnedViews(a,b,true); Node c=r[0]; return c.Value;", "SHP3014")]
    [InlineData("Node[] a=new[] { Make(1) }; Node[] b=new[] { Make(7) }; Node c=Nodes(ref a[0],ref b[0],true); return c.Value;", "SHP3014")]
    [InlineData("Node[] a=new[] { Make(1),Make(7) }; Node c=Nodes(ref a[0],ref a[1],false); return c.Value;", "SHP3014")]
    [InlineData("Node a=Make(1); Node[] b=new[] { Make(7) }; Node c=Nodes(ref a,ref b[0],true); return c.Value;", "SHP3014")]
    [InlineData("Node a=Make(1); Node[] b=new[] { Make(7) }; Node c=Nodes(ref b[0],ref a,true); return c.Value;", "SHP3014")]
    [InlineData("List<int> a=new(); a.Add(1); List<int> b=new(); b.Add(7); ref readonly List<int> r=ref Lists(in a,in b,true); b.Add(11); return r[0];", "OWN2002")]
    public void Every_candidate_preserves_permissions_liveness_and_initialization(string body, string code)
    {
        var compilation = FrontendTests.Compile(MultiSourceBorrowCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Lir_keeps_actual_result_pointers_and_every_source_parent()
    {
        var compilation = FrontendTests.Compile(MultiSourceBorrowCases.Source(
            "int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref Select(ref p,ref q,false); r++; return a+b;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var main = compilation.Lir!.Functions.Single(f => f.Symbol.Name == "Main");
        var starts = main.Blocks.SelectMany(b => b.Instructions).OfType<LirBorrowStart>().ToArray();
        var result = Assert.Single(starts, b => b.Loan.StartsWith("return"));
        Assert.NotNull(result.Source.AddressReference);
        Assert.Equal(["a", "b"], result.Source.Sources.Select(s => s.Root.Name));
        Assert.All(result.Source.Sources, s => Assert.StartsWith("local", s.ThroughLoan));
        var local = starts.Last();
        Assert.All(local.Source.Sources, s => Assert.Equal(result.Loan, s.ThroughLoan));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    public void Ownership_ir_tracks_each_candidate_parent_and_releases_after_last_use(string owner)
    {
        var prefix = new OwnershipOperation[] {
            new Allocate("a", "A"), new Allocate("b", "B"),
            new Borrow("p", "a", BorrowKind.Exclusive),
            new Borrow("q", "b", BorrowKind.Exclusive),
            new Borrow("r", "a", BorrowKind.Exclusive, Alternatives: [new("a", ParentLoan: "p"), new("b", ParentLoan: "q")])
        };
        var invalid = new OwnershipProgram([new("a"), new("b")], [new(0,
            [.. prefix, new WriteOwner(owner, "conflict"), new WriteLoan("r")], new OwnershipReturn())]);
        Assert.Contains(OwnershipChecker.Check(invalid).Diagnostics, d => d.Code == "OWN2002" && d.Site == "conflict");
        var valid = invalid with { Blocks = [new(0, [.. prefix, new WriteLoan("r"), new WriteOwner("a"), new WriteOwner("b")], new OwnershipReturn())] };
        var result = OwnershipChecker.Check(valid);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }

    [Fact]
    public void Ownership_ir_rejects_a_parent_cycle_hidden_in_a_nonfirst_candidate()
    {
        var program = new OwnershipProgram([new("a"), new("b")], [new(0, [
            new Borrow("p", "a", BorrowKind.Shared, Alternatives: [new("a"), new("b", ParentLoan: "q")]),
            new Borrow("q", "b", BorrowKind.Shared, ParentLoan: "p")
        ], new OwnershipReturn())]);
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN0001" && d.Message.Contains("成环"));
    }

    [Theory]
    [InlineData(false, "a")]
    [InlineData(false, "b")]
    [InlineData(true, "a")]
    [InlineData(true, "b")]
    public void Candidate_and_parent_liveness_crosses_branches_and_loop_backedges(bool loop, string owner)
    {
        var program = new OwnershipProgram([new("a"), new("b")], [
            new(0, [new Allocate("a", "A"), new Allocate("b", "B"),
                new Borrow("p", "a", BorrowKind.Exclusive), new Borrow("q", "b", BorrowKind.Exclusive),
                new Borrow("r", "a", BorrowKind.Exclusive, Alternatives: [new("a", ParentLoan: "p"), new("b", ParentLoan: "q")])], new OwnershipGoto(1)),
            new(1, [new WriteOwner(owner, "conflict")], new OwnershipBranch("choose", 2, 3)),
            new(2, [new ReadLoan("r")], new OwnershipGoto(loop ? 1 : 3)),
            new(3, [new ReadLoan("r")], new OwnershipReturn())
        ]);
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2002" && d.Site == "conflict");
    }

    [Fact]
    public void A_candidate_parent_must_be_active_and_writable_even_when_it_is_not_first()
    {
        foreach (var readonlyParent in new[] { false, true })
        {
            var program = new OwnershipProgram([new("a"), new("b")], [new(0, [
                new Allocate("a", "A"), new Allocate("b", "B"),
                new Borrow("p", "a", BorrowKind.Exclusive),
                new Borrow("q", "b", readonlyParent ? BorrowKind.Shared : BorrowKind.Exclusive),
                .. (readonlyParent ? Array.Empty<OwnershipOperation>() : [new EndLoan("q")]),
                new Borrow("r", "a", BorrowKind.Exclusive, Alternatives: [new("a", ParentLoan: "p"), new("b", ParentLoan: "q")]),
                new WriteLoan("r")
            ], new OwnershipReturn())]);
            Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == (readonlyParent ? "OWN2003" : "OWN2004"));
        }
    }

    [Fact]
    public void Conditional_initialization_does_not_initialize_all_possible_sources()
    {
        var program = new OwnershipProgram([new("a"), new("b")], [new(0, [
            new Borrow("r", "a", BorrowKind.Exclusive, TwoPhase: true, Output: true, Alternatives: [new("a"), new("b")]),
            new ActivateLoan("r"),
            new AccessThroughLoan("r", new InitializeField("a", "", Conditional: true)),
            new AccessThroughLoan("r", new InitializeField("b", "", Conditional: true)),
            new EndLoan("r"), new ReadOwner("a", "read-a"), new ReadOwner("b", "read-b")
        ], new OwnershipReturn())]);
        var result = OwnershipChecker.Check(program);
        Assert.Contains(result.Diagnostics, d => d.Code == "OWN2001" && d.Site == "read-a");
        Assert.Contains(result.Diagnostics, d => d.Code == "OWN2001" && d.Site == "read-b");
    }

    [Fact]
    public void A_group_can_include_overlapping_paths_without_conflicting_with_itself()
    {
        var program = new OwnershipProgram([new("a", [new("", IsHandle: true), new("0", IsHandle: true)])], [new(0, [
            new Allocate("a", "A"),
            new Borrow("r", "a", BorrowKind.Exclusive, Alternatives: [new("a"), new("a", "0")]),
            new WriteLoan("r"), new WriteOwner("a")
        ], new OwnershipReturn())]);
        var result = OwnershipChecker.Check(program);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }
}
