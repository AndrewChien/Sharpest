using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BorrowRestorationTests
{
    [Fact]
    public void A_move_followed_by_a_write_to_the_same_selected_reference_restores_all_candidates()
    {
        var compilation=FrontendTests.Compile(BorrowRestorationCases.Source(
            "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r=Make(11); return a.Value+b.Value+old.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(19,compilation.InterpretWithResources().ExitCode);
    }

    [Theory]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; return r.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; Node later=r; r=Make(11); return later.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; if(Flag()) r=Make(11); return a.Value+b.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; Build(out r); return a.Value+b.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node old=Choose(ref a,ref b,false); Choose(ref a,ref b,false)=Make(11); return a.Value+b.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; ref Node s=ref r; s=Make(11); return a.Value+b.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r=old; return old.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; a=Make(11); r=Make(13); return a.Value+b.Value;", "OWN2002")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref readonly Node r=ref(true?ref a:ref b); Node old=r; return old.Value;", "OWN2003")]
    [InlineData("Node a=Make(1); Node b; ref Node r=ref Choose(ref a,ref b,true); Node old=r; r=Make(11); return a.Value+b.Value;", "SHP2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); for(int i=0;i<2;i++) { ref Node r=ref Choose(ref a,ref b,(i&1)==0); Node old=r; if(i==0) continue; r=Make(11); } return a.Value+b.Value;", "OWN2001")]
    [InlineData("Owned a=new() { Left=Make(1),Right=Make(3) }; Owned b=new() { Left=Make(7),Right=Make(9) }; ref Owned r=ref(true?ref a:ref b); Owned old=r; r.Left=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Owned a=new() { Left=Make(1),Right=Make(3) }; Owned b=new() { Left=Make(7),Right=Make(9) }; ref Owned r=ref(true?ref a:ref b); Node old=r.Left; r.Right=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r.Value=11; r=Make(13); return a.Value+b.Value;", "OWN2001")]
    public void Restoration_requires_the_same_initialized_selection_on_every_path(string body,string code)
    {
        var source=BorrowRestorationCases.Source(body).Replace("public static int Main()",
            "static void Build(out Node value) { value=Make(11); }\npublic static int Main()");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Repair_facts_survive_only_when_present_on_both_incoming_paths(bool takeBothBranches)
    {
        var blocks=new OwnershipBlock[] {
            new(0,Prefix(),new OwnershipBranch("choose",1,2)),
            new(1,Take(),new OwnershipGoto(3)),
            new(2,takeBothBranches?Take():[],new OwnershipGoto(3)),
            new(3,[.. Repair(),new ReadOwner("a","after"),new ReadOwner("b","after")],new OwnershipReturn())
        };
        var result=OwnershipChecker.Check(Graph(blocks));
        if(takeBothBranches) Assert.True(result.Success,string.Join("\n",result.Diagnostics));
        else Assert.Contains(result.Diagnostics,d=>d.Code=="OWN2001"&&d.Site=="after");
    }

    [Fact]
    public void A_selection_can_remain_moved_across_an_unrelated_loop_and_then_be_repaired()
    {
        var result=OwnershipChecker.Check(Graph(
            new(0,[.. Prefix(),.. Take()],new OwnershipGoto(1)),
            new(1,[new Allocate("d","unrelated")],new OwnershipBranch("again",1,2)),
            new(2,[.. Repair(),new ReadOwner("a"),new ReadOwner("b")],new OwnershipReturn())));
        Assert.True(result.Success,string.Join("\n",result.Diagnostics));
    }

    [Theory]
    [InlineData("other-loan")]
    [InlineData("partial-write")]
    [InlineData("recreated-loan")]
    public void An_intervening_write_or_a_new_selection_cannot_reuse_old_repair_facts(string change)
    {
        OwnershipOperation[] intervening=change switch {
            "other-loan"=>[
                new Borrow("s","a",BorrowKind.Exclusive,ParentLoan:"r",TwoPhase:true,Output:true,
                    Alternatives:[new("a",ParentLoan:"r"),new("b",ParentLoan:"r")]),
                new ActivateLoan("s"),
                new AccessThroughLoan("s",new InitializeField("a","",Conditional:true)),
                new AccessThroughLoan("s",new InitializeField("b","",Conditional:true)),new EndLoan("s")],
            "partial-write"=>[new AccessThroughLoan("r",new InitializeField("a","0",Conditional:true))],
            _=>[]
        };
        var blocks=change=="recreated-loan" ? new OwnershipBlock[] {
            new(0,[new Allocate("a","A"),new Allocate("b","B")],new OwnershipGoto(1)),
            new(1,[Prefix()[^1],.. Take()],new OwnershipBranch("again",1,2)),
            new(2,[.. Repair(),new ReadOwner("a","after"),new ReadOwner("b","after")],new OwnershipReturn())
        } : [new(0,[.. Prefix(),.. Take(),.. intervening,.. Repair(),new ReadOwner("a","after"),new ReadOwner("b","after")],new OwnershipReturn())];
        var result=OwnershipChecker.Check(Graph(blocks));
        Assert.Contains(result.Diagnostics,d=>d.Code=="OWN2001"&&d.Site=="after");
    }

    [Fact]
    public void Overlapping_candidates_cannot_establish_a_repair_proof()
    {
        var result=OwnershipChecker.Check(Graph(new OwnershipBlock(0,[
            new Allocate("a","A"),
            new Borrow("r","a",BorrowKind.Exclusive,Alternatives:[new("a"),new("a","0")]),
            new AccessThroughLoan("r",new TakeField("a","","c",Conditional:true)),
            new AccessThroughLoan("r",new InitializeField("a","",Conditional:true)),
            new ReadOwner("a","after")],new OwnershipReturn())));
        Assert.Contains(result.Diagnostics,d=>d.Code=="OWN2001"&&d.Site=="after");
    }

    private static OwnershipOperation[] Prefix()=>[
        new Allocate("a","A"),new Allocate("b","B"),
        new Borrow("r","a",BorrowKind.Exclusive,Alternatives:[new("a"),new("b")])];
    private static OwnershipOperation[] Take()=>[
        new AccessThroughLoan("r",new TakeField("a","","c",Conditional:true)),
        new AccessThroughLoan("r",new TakeField("b","","c",Conditional:true))];
    private static OwnershipOperation[] Repair()=>[
        new AccessThroughLoan("r",new InitializeField("a","",Conditional:true)),
        new AccessThroughLoan("r",new InitializeField("b","",Conditional:true))];
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks)=>new([
        new("a",[new("",IsHandle:true),new("0")]),new("b",[new("",IsHandle:true),new("0")]),new("c"),new("d")],blocks);
}
