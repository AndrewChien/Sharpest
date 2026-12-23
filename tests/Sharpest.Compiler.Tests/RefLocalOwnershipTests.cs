using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RefLocalOwnershipTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Valid("read-write", Root(), Read("r"), Write("r"));
        yield return Valid("nll", Root(), Read("r"), new WriteOwner("a"));
        yield return Valid("child-nll", Root(), Child(), Write("s"), Write("r"));
        yield return Valid("shared-child", Root(), Child(BorrowKind.Shared), Read("r"), Read("s"));
        yield return Valid("disjoint-children", Root(), Child(path: "0"), Child(loan: "t", path: "1"), Write("s", "0"), Write("t", "1"));
        yield return Valid("move-restore", Root(), new AccessThroughLoan("r", new TakeField("a", "0", "b")), Write("r", "0"), Read("r"));
        yield return Valid("child-staged", Root(), new Borrow("s", "a", BorrowKind.Exclusive, ParentLoan: "r", TwoPhase: true),
            Read("r"), new ActivateLoan("s"), new WriteLoan("s"));
        yield return Invalid("owner-read", "OWN2002", Root(), new ReadOwner("a"), Read("r"));
        yield return Invalid("owner-write", "OWN2002", Root(), new WriteOwner("a"), Read("r"));
        yield return Invalid("parent-write", "OWN2002", Root(), Child(), Write("r"), Read("s"));
        yield return Invalid("parent-call", "OWN2002", Root(), Child(), new ReadLoan("r"), Read("s"));
        yield return Invalid("parent-ref-call", "OWN2002", Root(), Child(), new WriteLoan("r"), Read("s"));
        yield return Invalid("sibling-reborrow", "OWN2002", Root(), Child(), Child(loan: "t"), Read("s"), Read("t"));
        yield return Invalid("shared-write", "OWN2003", Root(BorrowKind.Shared), Write("r"));
        yield return Invalid("shared-move", "OWN2003", Root(BorrowKind.Shared), new AccessThroughLoan("r", new TakeField("a", "0", "b")));
        yield return Invalid("shared-upgrade", "OWN2003", Root(BorrowKind.Shared), Child(), Read("s"));
        yield return Invalid("inactive-parent", "OWN2004", Root(), new EndLoan("r"), Child(), Read("s"));
        yield return Invalid("end-parent", "OWN2004", Root(), Child(), new EndLoan("r"), Read("s"));
        yield return Invalid("missing-loan", "OWN0001", Read("missing"));
        yield return Invalid("other-owner", "OWN0001", Root(), new AccessThroughLoan("r", new ReadOwner("b")));
        yield return Invalid("outside-path", "OWN0001", new Borrow("r", "a", BorrowKind.Exclusive, Path: "0"), Read("r", "1"));
        yield return Invalid("nested-wrapper", "OWN0001", Root(), new AccessThroughLoan("r", Read("r")));
        yield return Invalid("allocate-wrapper", "OWN0001", Root(), new AccessThroughLoan("r", new Allocate("a", "A")));
        yield return Invalid("unknown-move-target", "OWN0001", Root(), new AccessThroughLoan("r", new TakeField("a", "0", "missing")));
        yield return Invalid("alias-move-target", "OWN0001", Root(), new AccessThroughLoan("r", new TakeField("a", "0", "a")));
        yield return Invalid("unknown-parent", "OWN0001", Child());
        yield return Invalid("wrong-parent-owner", "OWN0001", new Borrow("r", "b", BorrowKind.Shared), Child());
        yield return Invalid("wrong-parent-path", "OWN0001", new Borrow("r", "a", BorrowKind.Exclusive, Path: "0"), Child(path: "1"));
        yield return Invalid("cyclic-parent", "OWN0001", new Borrow("r", "a", BorrowKind.Shared, ParentLoan: "s"), Child(BorrowKind.Shared));
        yield return Invalid("self-parent", "OWN0001", new Borrow("r", "a", BorrowKind.Shared, ParentLoan: "r"));
        yield return Invalid("address-parent", "OWN0001", new Borrow("r", "a", BorrowKind.Shared, AddressOnly: true), Child());
        yield return Invalid("address-access", "OWN0001", new Borrow("r", "a", BorrowKind.Shared, AddressOnly: true), Read("r"));
        yield return Invalid("reserved-access", "OWN2007", new Borrow("r", "a", BorrowKind.Exclusive, TwoPhase: true), Read("r"));
        yield return Invalid("reserved-parent", "OWN2007", new Borrow("r", "a", BorrowKind.Exclusive, TwoPhase: true), Child());
        yield return Invalid("moved-source", "OWN2001", Root(), new AccessThroughLoan("r", new TakeField("a", "0", "b")), Read("r", "0"));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Source_permissions_and_paths_are_checked(string name, OwnershipOperation[] operations, string? error)
    {
        _ = name;
        var result = OwnershipChecker.Check(Graph(new OwnershipBlock(0, [new Allocate("a", "A"), .. operations], new OwnershipReturn())));
        if (error is null) Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        else Assert.Contains(result.Diagnostics, d => d.Code == error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Child_use_keeps_ancestors_live_across_branches_and_backedges(bool loop)
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Root(), Child()], new OwnershipGoto(1)),
            new(1, [new WriteOwner("a", "invalid")], new OwnershipBranch("choose", 2, 3)),
            new(2, [Read("s")], new OwnershipGoto(loop ? 1 : 3)),
            new(3, [Read("s")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2002" && d.Site == "invalid");
    }

    [Fact]
    public void Child_must_be_established_on_all_paths()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Root()], new OwnershipBranch("choose", 1, 2)),
            new(1, [Child()], new OwnershipGoto(3)), new(2, [], new OwnershipGoto(3)),
            new(3, [new AccessThroughLoan("s", new ReadOwner("a"), "use")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2004" && d.Site == "use");
    }

    [Fact]
    public void A_loan_can_be_reborrowed_again_on_each_loop_iteration()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Root()], new OwnershipGoto(1)),
            new(1, [Child(), Write("s")], new OwnershipBranch("again", 1, 2)),
            new(2, [Write("r"), new WriteOwner("a")], new OwnershipReturn()));
        var result = OwnershipChecker.Check(program);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }

    private static Borrow Root(BorrowKind kind = BorrowKind.Exclusive) => new("r", "a", kind);
    private static Borrow Child(BorrowKind kind = BorrowKind.Exclusive, string loan = "s", string path = "") => new(loan, "a", kind, Path: path, ParentLoan: "r");
    private static AccessThroughLoan Read(string loan, string path = "") => new(loan, new ReadOwner("a", Path: path));
    private static AccessThroughLoan Write(string loan, string path = "") => new(loan, new InitializeField("a", path));
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks) => new([new("a", [new("0"), new("1")]), new("b")], blocks);
    private static object[] Valid(string name, params OwnershipOperation[] operations) => [name, operations, null!];
    private static object[] Invalid(string name, string error, params OwnershipOperation[] operations) => [name, operations, error];
}
