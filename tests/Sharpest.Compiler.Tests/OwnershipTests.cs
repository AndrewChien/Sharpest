using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnershipTests
{
    public static IEnumerable<object[]> LinearCases()
    {
        yield return Valid("allocation-read", new Allocate("a", "A"), new ReadOwner("a"));
        yield return Valid("unique-move", new Allocate("a", "A"), new Move("a", "b"), new ReadOwner("b"));
        yield return Invalid("use-after-move", "OWN2001", new Allocate("a", "A"), new Move("a", "b"), new ReadOwner("a"));
        yield return Invalid("double-dispose", "OWN2001", new Allocate("a", "A"), new DisposeOwner("a"), new DisposeOwner("a"));
        yield return Invalid("read-uninitialized", "OWN2001", new ReadOwner("a"));
        yield return Invalid("move-uninitialized", "OWN2001", new Move("a", "b"));
        yield return Valid("reinitialize-moved", new Allocate("a", "A"), new Move("a", "b"), new Allocate("a", "B"), new ReadOwner("a"));
        yield return Valid("reinitialize-disposed", new Allocate("a", "A"), new DisposeOwner("a"), new Allocate("a", "B"));
        yield return Valid("shared-shared", new Allocate("a", "A"), new Borrow("s1", "a", BorrowKind.Shared),
            new Borrow("s2", "a", BorrowKind.Shared), new ReadLoan("s1"), new ReadLoan("s2"));
        yield return Valid("shared-owner-read", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new ReadOwner("a"), new ReadLoan("s"));
        yield return Invalid("write-during-shared", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new WriteOwner("a"), new ReadLoan("s"));
        yield return Invalid("move-during-shared", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new Move("a", "b"), new ReadLoan("s"));
        yield return Invalid("dispose-during-shared", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new DisposeOwner("a"), new ReadLoan("s"));
        yield return Invalid("replace-during-shared", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new Allocate("a", "B"), new ReadLoan("s"));
        yield return Valid("exclusive-write", new Allocate("a", "A"), new Borrow("m", "a", BorrowKind.Exclusive),
            new WriteLoan("m"), new ReadLoan("m"));
        yield return Invalid("owner-read-during-exclusive", "OWN2002", new Allocate("a", "A"),
            new Borrow("m", "a", BorrowKind.Exclusive), new ReadOwner("a"), new WriteLoan("m"));
        yield return Invalid("exclusive-exclusive", "OWN2002", new Allocate("a", "A"),
            new Borrow("m1", "a", BorrowKind.Exclusive), new Borrow("m2", "a", BorrowKind.Exclusive),
            new WriteLoan("m1"), new WriteLoan("m2"));
        yield return Invalid("exclusive-after-shared", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new Borrow("m", "a", BorrowKind.Exclusive), new ReadLoan("s"), new WriteLoan("m"));
        yield return Invalid("write-through-shared", "OWN2003", new Allocate("a", "A"),
            new Borrow("s", "a", BorrowKind.Shared), new WriteLoan("s"));
        yield return Valid("nll-last-use", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new ReadLoan("s"), new WriteOwner("a"));
        yield return Valid("explicit-end", new Allocate("a", "A"), new Borrow("m", "a", BorrowKind.Exclusive),
            new WriteLoan("m"), new EndLoan("m"), new ReadOwner("a"));
        yield return Invalid("use-after-end", "OWN2004", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new EndLoan("s"), new ReadLoan("s"));
        yield return Valid("independent-owners", new Allocate("a", "A"), new Allocate("b", "B"),
            new Borrow("m", "a", BorrowKind.Exclusive), new WriteOwner("b"), new WriteLoan("m"));
        yield return Invalid("borrow-before-initialization", "OWN2001", new Borrow("s", "a", BorrowKind.Shared), new ReadLoan("s"));
        yield return Invalid("overwrite-borrowed-target", "OWN2002", new Allocate("a", "A"), new Allocate("b", "B"),
            new Borrow("s", "b", BorrowKind.Shared), new Move("a", "b"), new ReadLoan("s"));
        yield return Valid("move-over-existing", new Allocate("a", "A"), new Allocate("b", "B"), new Move("a", "b"));
        yield return Valid("self-move", new Allocate("a", "A"), new Move("a", "a"), new ReadOwner("a"));
        yield return Valid("reallocate-existing", new Allocate("a", "A"), new Allocate("a", "B"));
        yield return Valid("drop-uninitialized", new DropOwner("a"), new ResetOwner("a"));
        yield return Valid("drop-moved", new Allocate("a", "A"), new Move("a", "b"), new DropOwner("a"));
        yield return Valid("reset-after-drop", new Allocate("a", "A"), new DropOwner("a"), new ResetOwner("a"), new Allocate("a", "B"));
        yield return Invalid("reset-live-owner", "OWN2005", new Allocate("a", "A"), new ResetOwner("a"));
        yield return Invalid("consume-uninitialized", "OWN2001", new ConsumeOwner("a"));
        yield return Invalid("read-consumed", "OWN2001", new Allocate("a", "A"), new ConsumeOwner("a"), new ReadOwner("a"));
        yield return Invalid("consume-borrowed", "OWN2002", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared),
            new ConsumeOwner("a"), new EndLoan("s"));
        yield return Valid("disjoint-shared-write", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared, Path: "0"),
            new WriteOwner("a", Path: "1"), new ReadLoan("s"));
        yield return Valid("disjoint-exclusive-read", new Allocate("a", "A"), new Borrow("m", "a", BorrowKind.Exclusive, Path: "0"),
            new ReadOwner("a", Path: "1"), new WriteLoan("m"));
        yield return Valid("disjoint-exclusive-loans", new Allocate("a", "A"), new Borrow("m1", "a", BorrowKind.Exclusive, Path: "0"),
            new Borrow("m2", "a", BorrowKind.Exclusive, Path: "1"), new WriteLoan("m1"), new WriteLoan("m2"));
        yield return Valid("field-identities-are-segments", new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared, Path: "1"),
            new WriteOwner("a", Path: "10"), new ReadLoan("s"));
        yield return Invalid("parent-shared-child-write", "OWN2002", new Allocate("a", "A"),
            new Borrow("s", "a", BorrowKind.Shared, Path: "0"), new WriteOwner("a", Path: "0.1"), new ReadLoan("s"));
        yield return Invalid("child-exclusive-parent-read", "OWN2002", new Allocate("a", "A"),
            new Borrow("m", "a", BorrowKind.Exclusive, Path: "0.1"), new ReadOwner("a", Path: "0"), new WriteLoan("m"));
        yield return Invalid("field-borrow-root-move", "OWN2002", new Allocate("a", "A"),
            new Borrow("s", "a", BorrowKind.Shared, Path: "0"), new Move("a", "b"), new ReadLoan("s"));
        yield return Invalid("field-borrow-root-replace", "OWN2002", new Allocate("a", "A"),
            new Borrow("s", "a", BorrowKind.Shared, Path: "0"), new Allocate("a", "B"), new ReadLoan("s"));
    }

    [Theory]
    [MemberData(nameof(LinearCases))]
    public void Linear_ownership_rules_and_resource_counts(string name, OwnershipOperation[] operations, string? error)
    {
        _ = name;
        var program = Linear(operations);
        var result = OwnershipChecker.Check(program);
        if (error is not null)
        {
            Assert.False(result.Success);
            Assert.Contains(result.Diagnostics, d => d.Code == error);
            Assert.Throws<InvalidOperationException>(() => ResourceTrace.Run(program));
        }
        else
        {
            Assert.True(result.Success, string.Join("\n", result.Diagnostics));
            var trace = ResourceTrace.Run(program);
            Assert.Equal(trace.AllocationCount, trace.DropCount);
        }
    }

    [Fact]
    public void Drop_order_follows_reverse_declaration_order_not_allocation_order()
    {
        var trace = ResourceTrace.Run(Linear(new Allocate("b", "B"), new Allocate("a", "A")));
        Assert.Equal(["allocate:B#1:b", "allocate:A#2:a", "drop:B#1:b", "drop:A#2:a"], trace.Events);
    }

    [Fact]
    public void Moved_target_is_dropped_exactly_once_and_old_target_is_released()
    {
        var trace = ResourceTrace.Run(Linear(new Allocate("a", "A"), new Allocate("b", "B"), new Move("a", "b")));
        Assert.Equal(["allocate:A#1:a", "allocate:B#2:b", "drop:B#2:b", "move:a->b", "drop:A#1:b"], trace.Events);
    }

    [Fact]
    public void Consumed_resource_transfers_out_of_the_function_without_a_local_drop()
    {
        var trace = ResourceTrace.Run(Linear(new Allocate("a", "A"), new ConsumeOwner("a"), new DropOwner("a")));
        Assert.Equal(1, trace.AllocationCount);
        Assert.Equal(0, trace.DropCount);
        Assert.Equal(1, trace.TransferCount);
        Assert.Equal(["allocate:A#1:a", "transfer:A#1:a"], trace.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Conditional_move_is_cleaned_on_each_actual_path(bool takeMove)
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipBranch("take-move", 1, 2)),
            new(1, [new Move("a", "b")], new OwnershipGoto(3)),
            new(2, [], new OwnershipGoto(3)),
            new(3, [], new OwnershipReturn()));
        var trace = ResourceTrace.Run(program, _ => takeMove);
        Assert.Equal(1, trace.AllocationCount);
        Assert.Equal(1, trace.DropCount);
        Assert.EndsWith(takeMove ? ":b" : ":a", trace.Events.Last());
    }

    [Fact]
    public void Maybe_moved_value_is_rejected_at_join()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipBranch("move", 1, 2)),
            new(1, [new Move("a", "b")], new OwnershipGoto(3)), new(2, [], new OwnershipGoto(3)),
            new(3, [new ReadOwner("a", "after-join")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2001" && d.Site == "after-join");
    }

    [Fact]
    public void Borrow_must_exist_on_every_path_to_use()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipBranch("borrow", 1, 2)),
            new(1, [new Borrow("s", "a", BorrowKind.Shared)], new OwnershipGoto(3)),
            new(2, [], new OwnershipGoto(3)),
            new(3, [new ReadLoan("s", "after-join")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2004" && d.Site == "after-join");
    }

    [Fact]
    public void Shared_borrow_can_be_used_on_each_successor_then_ends()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared)], new OwnershipBranch("path", 1, 2)),
            new(1, [new ReadLoan("s")], new OwnershipGoto(3)),
            new(2, [new ReadLoan("s")], new OwnershipGoto(3)),
            new(3, [new WriteOwner("a")], new OwnershipReturn()));
        Assert.True(OwnershipChecker.Check(program).Success);
        Assert.Equal(1, ResourceTrace.Run(program, _ => true).DropCount);
        Assert.Equal(1, ResourceTrace.Run(program, _ => false).DropCount);
    }

    [Fact]
    public void Loop_backedge_exposes_repeated_move()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A")], new OwnershipGoto(1)),
            new(1, [new Move("a", "b", "loop-move")], new OwnershipBranch("again", 1, 2)),
            new(2, [], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2001" && d.Site == "loop-move");
    }

    [Fact]
    public void Loop_reinitialization_restores_ownership()
    {
        var program = Graph(
            new(0, [], new OwnershipGoto(1)),
            new(1, [new Allocate("a", "A"), new Move("a", "b")], new OwnershipBranch("again", 1, 2)),
            new(2, [], new OwnershipReturn()));
        var iterations = 0;
        var trace = ResourceTrace.Run(program, _ => ++iterations < 3);
        Assert.Equal(3, trace.AllocationCount);
        Assert.Equal(3, trace.DropCount);
    }

    [Fact]
    public void Borrow_live_across_backedge_protects_owner()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), new Borrow("s", "a", BorrowKind.Shared)], new OwnershipGoto(1)),
            new(1, [new WriteOwner("a", "loop-write")], new OwnershipBranch("again", 1, 2)),
            new(2, [new ReadLoan("s")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2002" && d.Site == "loop-write");
    }

    [Fact]
    public void Malformed_ir_is_diagnosed_before_analysis()
    {
        var program = Graph(new OwnershipBlock(0, [new ReadOwner("missing")], new OwnershipGoto(99)));
        Assert.All(OwnershipChecker.Check(program).Diagnostics, d => Assert.Equal("OWN0001", d.Code));
        Assert.Equal(2, OwnershipChecker.Check(program).Diagnostics.Count);
    }

    private static OwnershipProgram Linear(params OwnershipOperation[] operations) =>
        Graph(new OwnershipBlock(0, operations, new OwnershipReturn()));
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks) => new([new("a"), new("b")], blocks);
    private static object[] Valid(string name, params OwnershipOperation[] operations) => [name, operations, null!];
    private static object[] Invalid(string name, string error, params OwnershipOperation[] operations) => [name, operations, error];
}
