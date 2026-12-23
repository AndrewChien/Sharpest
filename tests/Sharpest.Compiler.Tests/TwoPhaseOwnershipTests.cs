using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TwoPhaseOwnershipTests
{
    public static IEnumerable<object[]> LinearCases()
    {
        yield return Valid("snapshot", Reserve(), new ReadOwner("a"), new ActivateLoan("r"), new WriteLoan("r"));
        yield return Valid("nested-shared", Reserve(), new Borrow("s", "a", BorrowKind.Shared),
            new ReadLoan("s"), new EndLoan("s"), new ActivateLoan("r"), new WriteLoan("r"));
        yield return Valid("existing-shared-nll", new Borrow("s", "a", BorrowKind.Shared), Reserve(),
            new ReadLoan("s"), new ActivateLoan("r"), new WriteLoan("r"));
        yield return Valid("reserved-nll", Reserve(), new ReadOwner("a"), new WriteOwner("a"));
        yield return Valid("cancel-reservation", Reserve(), new EndLoan("r"), new WriteOwner("a"));
        yield return Valid("end-active", Reserve(), new ActivateLoan("r"), new ReadLoan("r"),
            new WriteLoan("r"), new EndLoan("r"), new WriteOwner("a"));
        yield return Valid("disjoint", Reserve("0"), new Borrow("s", "a", BorrowKind.Shared, Path: "1"),
            new WriteOwner("a", Path: "2"), new ActivateLoan("r"), new WriteLoan("r"), new ReadLoan("s"));
        yield return Invalid("write-reserved", "OWN2002", Reserve(), new WriteOwner("a"), new ActivateLoan("r"));
        yield return Invalid("move-reserved", "OWN2002", Reserve(), new Move("a", "b"), new ActivateLoan("r"));
        yield return Invalid("consume-reserved", "OWN2002", Reserve(), new ConsumeOwner("a"), new ActivateLoan("r"));
        yield return Invalid("dispose-reserved", "OWN2002", Reserve(), new DisposeOwner("a"), new ActivateLoan("r"));
        yield return Invalid("drop-reserved", "OWN2002", Reserve(), new DropOwner("a"), new ActivateLoan("r"));
        yield return Invalid("replace-reserved", "OWN2002", Reserve(), new Allocate("a", "B"), new ActivateLoan("r"));
        yield return Invalid("read-loan-before-active", "OWN2007", Reserve(), new ReadLoan("r"));
        yield return Invalid("write-loan-before-active", "OWN2007", Reserve(), new WriteLoan("r"));
        yield return Invalid("activation-after-end", "OWN2004", Reserve(), new EndLoan("r"), new ActivateLoan("r"));
        yield return Invalid("double-activation", "OWN2007", Reserve(), new ActivateLoan("r"), new ActivateLoan("r"));
        yield return Invalid("active-owner-read", "OWN2002", Reserve(), new ActivateLoan("r"), new ReadOwner("a"), new EndLoan("r"));
        yield return Invalid("live-shared-at-activation", "OWN2002", Reserve(), new Borrow("s", "a", BorrowKind.Shared),
            new ActivateLoan("r"), new ReadLoan("s"));
        yield return Invalid("two-reservations", "OWN2002", Reserve(), new Borrow("other", "a", BorrowKind.Exclusive, TwoPhase: true),
            new ActivateLoan("r"), new ActivateLoan("other"));
        yield return Invalid("active-before-reservation", "OWN2002", new Borrow("m", "a", BorrowKind.Exclusive),
            Reserve(), new EndLoan("m"), new ActivateLoan("r"));
        yield return Invalid("parent-replace", "OWN2002", Reserve("0.1"), new Allocate("a", "B"), new ActivateLoan("r"));
        yield return Invalid("child-write", "OWN2002", Reserve("0"), new WriteOwner("a", Path: "0.1"), new ActivateLoan("r"));
        yield return Invalid("shared-reservation", "OWN0001", new Borrow("s", "a", BorrowKind.Shared, TwoPhase: true));
        yield return Invalid("activate-ordinary-borrow", "OWN0001", new Borrow("m", "a", BorrowKind.Exclusive), new ActivateLoan("m"));
        yield return Invalid("activate-unknown", "OWN0001", new ActivateLoan("unknown"));
    }

    [Theory]
    [MemberData(nameof(LinearCases))]
    public void Phases_protect_resources_until_activation_and_end(string name, OwnershipOperation[] operations, string? error)
    {
        _ = name;
        var program = Graph(new OwnershipBlock(0, [new Allocate("a", "A"), .. operations], new OwnershipReturn()));
        var result = OwnershipChecker.Check(program);
        if (error is null)
        {
            Assert.True(result.Success, string.Join("\n", result.Diagnostics));
            Assert.Equal(1, ResourceTrace.Run(program).DropCount);
        }
        else
        {
            Assert.Contains(result.Diagnostics, d => d.Code == error);
            Assert.Throws<InvalidOperationException>(() => ResourceTrace.Run(program));
        }
    }

    [Fact]
    public void Both_branches_may_read_and_then_activate_at_the_join()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Reserve()], new OwnershipBranch("choose", 1, 2)),
            new(1, [new Borrow("s", "a", BorrowKind.Shared), new ReadLoan("s"), new EndLoan("s")], new OwnershipGoto(3)),
            new(2, [new ReadOwner("a")], new OwnershipGoto(3)),
            new(3, [new ActivateLoan("r"), new WriteLoan("r"), new EndLoan("r")], new OwnershipReturn()));
        Assert.True(OwnershipChecker.Check(program).Success);
        Assert.Equal(1, ResourceTrace.Run(program, _ => true).DropCount);
        Assert.Equal(1, ResourceTrace.Run(program, _ => false).DropCount);
    }

    [Theory]
    [InlineData(false, "OWN2007")]
    [InlineData(true, "OWN2004")]
    public void Activation_must_be_definite_before_access(bool endInstead, string code)
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Reserve()], new OwnershipBranch("choose", 1, 2)),
            new(1, [new ActivateLoan("r")], new OwnershipGoto(3)),
            new(2, endInstead ? [new EndLoan("r")] : [], new OwnershipGoto(3)),
            new(3, [new WriteLoan("r", "use")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == code && d.Site == "use");
    }

    [Fact]
    public void Activation_on_one_path_still_blocks_owner_reads_at_join()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Reserve()], new OwnershipBranch("choose", 1, 2)),
            new(1, [new ActivateLoan("r")], new OwnershipGoto(3)),
            new(2, [], new OwnershipGoto(3)),
            new(3, [new ReadOwner("a", "read"), new EndLoan("r")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2002" && d.Site == "read");
    }

    [Fact]
    public void Reservation_must_exist_on_every_path_to_activate()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipBranch("choose", 1, 2)),
            new(1, [Reserve()], new OwnershipGoto(3)),
            new(2, [], new OwnershipGoto(3)),
            new(3, [new ActivateLoan("r", "activate")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2004" && d.Site == "activate");
    }

    [Fact]
    public void Each_branch_can_activate_before_a_shared_join()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Reserve()], new OwnershipBranch("choose", 1, 2)),
            new(1, [new ActivateLoan("r")], new OwnershipGoto(3)),
            new(2, [new ActivateLoan("r")], new OwnershipGoto(3)),
            new(3, [new WriteLoan("r"), new EndLoan("r")], new OwnershipReturn()));
        Assert.True(OwnershipChecker.Check(program).Success);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Backedge_rejects_repeated_activation_and_use_before_first_activation(bool readBefore)
    {
        var operations = readBefore
            ? new OwnershipOperation[] { new WriteLoan("r", "use"), new ActivateLoan("r", "activate") }
            : [new ActivateLoan("r", "activate"), new WriteLoan("r", "use")];
        var program = Graph(
            new(0, [new Allocate("a", "A"), Reserve()], new OwnershipGoto(1)),
            new(1, operations, new OwnershipBranch("again", 1, 2)),
            new(2, [new EndLoan("r")], new OwnershipReturn()));
        var result = OwnershipChecker.Check(program);
        Assert.Contains(result.Diagnostics, d => d.Code == "OWN2007" && d.Site == "activate");
        if (readBefore) Assert.Contains(result.Diagnostics, d => d.Code == "OWN2007" && d.Site == "use");
    }

    [Fact]
    public void Loop_can_reserve_activate_and_end_on_each_iteration()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipGoto(1)),
            new(1, [Reserve(), new ReadOwner("a"), new ActivateLoan("r"), new WriteLoan("r"), new EndLoan("r")],
                new OwnershipBranch("again", 1, 2)),
            new(2, [new WriteOwner("a")], new OwnershipReturn()));
        Assert.True(OwnershipChecker.Check(program).Success);
        var iterations = 0;
        Assert.Equal(1, ResourceTrace.Run(program, _ => ++iterations < 3).DropCount);
    }

    private static Borrow Reserve(string path = "") => new("r", "a", BorrowKind.Exclusive, Path: path, TwoPhase: true);
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks) => new([new("a"), new("b")], blocks);
    private static object[] Valid(string name, params OwnershipOperation[] operations) => [name, operations, null!];
    private static object[] Invalid(string name, string error, params OwnershipOperation[] operations) => [name, operations, error];
}
