using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BorrowProjectionTests
{
    [Fact]
    public void The_same_selected_struct_can_restore_a_moved_owned_field()
    {
        var compilation=FrontendTests.Compile(BorrowRestorationCases.Source(
            "Owned a=new() { Left=Make(1),Right=Make(3) }; Owned b=new() { Left=Make(7),Right=Make(9) }; ref Owned r=ref(false?ref a:ref b); Node old=r.Left; r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(31,compilation.InterpretWithResources().ExitCode);
    }

    [Theory]
    [InlineData("Node old=r.Left; return r.Left.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; Node again=r.Left; r.Left=Make(11); return again.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; r.Right=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; if(Flag()) r.Left=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Pair old=r; r.Left=Make(11); return a.Right.Value+b.Right.Value;", "OWN2001")]
    [InlineData("Pair old=r; r.Left=Make(11); return Read(in r);", "OWN2001")]
    [InlineData("Node old=r.Left; ref Node child=ref r.Left; child=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; Build(out r.Left); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; r.Left=old; return old.Value;", "OWN2001")]
    [InlineData("Node old=r.Left; a.Left=Make(11); r.Left=Make(13); return a.Left.Value+b.Left.Value;", "OWN2002")]
    public void Partial_wrong_or_unrelated_field_writes_do_not_restore_a_moved_value(string body,string code)
    {
        var source=BorrowProjectionCases.Source("Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); "+body)
            .Replace("public static int Main()", "static int Read(in Pair value) => value.Left.Value; static void Build(out Node value) { value=Make(11); } public static int Main()");
        Reject(source,code);
    }

    [Theory]
    [InlineData("Box a=NewBox(1); Box b=NewBox(7); ref Box r=ref(false?ref a:ref b); Box old=r; r.Left=Make(11); r=NewBox(13); return old.Left.Value;", "OWN2001")]
    [InlineData("Wrapper a=new() { Child=NewBox(1) }; Wrapper b=new() { Child=NewBox(7) }; ref Wrapper r=ref(false?ref a:ref b); Box old=r.Child; r.Child.Left=Make(11); r.Child=NewBox(13); return old.Left.Value;", "OWN2001")]
    [InlineData("Nested a=new() { Data=NewPair(1),Tag=3 }; Nested b=new() { Data=NewPair(7),Tag=5 }; ref Nested r=ref(false?ref a:ref b); Nested old=r; r.Data.Left=Make(11); r.Data.Right=Make(13); return r.Tag;", "OWN2001")]
    [InlineData("Pair a=NewPair(1); Pair b=NewPair(7); ref readonly Pair r=ref(false?ref a:ref b); Node old=r.Left; return old.Value;", "OWN2003")]
    [InlineData("Pair a=NewPair(1); Pair b=NewPair(7); Node old=Pick(ref a,ref b,false).Left; Pick(ref a,ref b,false).Left=Make(11); return a.Left.Value+b.Left.Value;", "OWN2001")]
    [InlineData("Pair[] a={ NewPair(1) }; Pair[] b={ NewPair(7) }; ref Pair r=ref(false?ref a[0]:ref b[0]); Node old=r.Left; r.Left=Make(11); return old.Value;", "SHP3014")]
    [InlineData("Pair a=NewPair(1); Pair b=NewPair(7); for(int i=0;i<2;i++) { ref Pair r=ref Pick(ref a,ref b,(i&1)==0); Node old=r.Left; if(i==0) continue; r.Left=Make(11); } return a.Left.Value+b.Left.Value;", "OWN2001")]
    public void Ancestors_copy_fields_permissions_and_element_origins_still_require_validity(string body,string code)
        => Reject(BorrowProjectionCases.Source(body),code);

    [Fact]
    public void A_projected_assignment_reserves_every_candidate_class_ancestor_during_its_rhs()
    {
        var source=BorrowProjectionCases.Source("Wrapper a=new() { Child=NewBox(1) }; Wrapper b=new() { Child=NewBox(7) }; ref Wrapper r=ref(false?ref a:ref b); Node old=r.Child.Left; r.Child.Left=Replace(ref r.Child); return old.Value;")
            .Replace("public static int Main()", "static Node Replace(ref Box value) { value=NewBox(13); return Make(11); } public static int Main()");
        Reject(source,"OWN2002");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_moved_struct_may_restore_one_subtree_without_restoring_its_sibling(bool finish)
    {
        OwnershipOperation[] operations=[.. Prefix(),.. Take(""),.. Put("0"),
            new AccessThroughLoan("r",new ReadOwner("a",Path:"0"),"field"),new AccessThroughLoan("r",new ReadOwner("b",Path:"0"),"field")];
        if(finish) operations=[.. operations,.. Put("1")];
        var result=OwnershipChecker.Check(Graph(new OwnershipBlock(0,
            [.. operations,new ReadOwner("a","whole"),new ReadOwner("b","whole")],new OwnershipReturn())));
        Assert.DoesNotContain(result.Diagnostics,d=>d.Site=="field");
        if(finish) Assert.True(result.Success,string.Join("\n",result.Diagnostics));
        else Assert.Contains(result.Diagnostics,d=>d.Site=="whole"&&d.Code=="OWN2001");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0.0")]
    public void An_ancestor_or_the_same_field_write_restores_a_moved_descendant(string written)
    {
        var result=OwnershipChecker.Check(Graph(new OwnershipBlock(0,
            [.. Prefix(),.. Take("0.0"),.. Put(written),new ReadOwner("a"),new ReadOwner("b")],new OwnershipReturn())));
        Assert.True(result.Success,string.Join("\n",result.Diagnostics));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Projected_repair_facts_are_intersected_at_cfg_joins(bool sameField)
    {
        var result=OwnershipChecker.Check(Graph(
            new(0,Prefix(),new OwnershipBranch("choose",1,2)),
            new(1,Take("0"),new OwnershipGoto(3)),
            new(2,Take(sameField?"0":"1"),new OwnershipGoto(3)),
            new(3,[.. Put("0"),.. Put("1"),new ReadOwner("a","after"),new ReadOwner("b","after")],new OwnershipReturn())));
        if(sameField) Assert.True(result.Success,string.Join("\n",result.Diagnostics));
        else Assert.Contains(result.Diagnostics,d=>d.Code=="OWN2001"&&d.Site=="after");
    }

    [Fact]
    public void A_child_loan_write_cannot_reuse_a_parent_loans_projected_facts()
    {
        var result=OwnershipChecker.Check(Graph(new OwnershipBlock(0,[.. Prefix(),.. Take("0"),
            new Borrow("s","a",BorrowKind.Exclusive,Path:"0",ParentLoan:"r",TwoPhase:true,Output:true,
                Alternatives:[new("a","0","r"),new("b","0","r")]),
            new ActivateLoan("s"),
            new AccessThroughLoan("s",new InitializeField("a","0",Conditional:true)),
            new AccessThroughLoan("s",new InitializeField("b","0",Conditional:true)),new EndLoan("s"),
            .. Put("0"),new ReadOwner("a","after"),new ReadOwner("b","after")],new OwnershipReturn())));
        Assert.Contains(result.Diagnostics,d=>d.Code=="OWN2001"&&d.Site=="after");
    }

    private static void Reject(string source,string code)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    private static OwnershipOperation[] Prefix()=>[
        new Allocate("a","A"),new Allocate("b","B"),
        new Borrow("r","a",BorrowKind.Exclusive,Alternatives:[new("a"),new("b")])];
    private static OwnershipOperation[] Take(string path)=>[
        new AccessThroughLoan("r",new TakeField("a",path,"old",Conditional:true)),
        new AccessThroughLoan("r",new TakeField("b",path,"old",Conditional:true))];
    private static OwnershipOperation[] Put(string path)=>[
        new AccessThroughLoan("r",new InitializeField("a",path,Conditional:true)),
        new AccessThroughLoan("r",new InitializeField("b",path,Conditional:true))];
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks)=>new([
        new("a",[new("0",IsHandle:true),new("0.0"),new("1",IsHandle:true)]),
        new("b",[new("0",IsHandle:true),new("0.0"),new("1",IsHandle:true)]),new("old")],blocks);
}
