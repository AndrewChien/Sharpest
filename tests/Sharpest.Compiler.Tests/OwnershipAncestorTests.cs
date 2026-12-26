using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnershipAncestorTests
{
    [Fact]
    public void Missing_ancestors_are_reported_in_depth_first_source_order()
    {
        var result = OwnershipChecker.Check(new([new("a"), new("b")],
        [
            new(0, [new Allocate("a", "A"), new Allocate("b", "B"), new ReadLoan("leaf", "before"),
                new Borrow("root-a", "a", BorrowKind.Exclusive),
                new Borrow("root-b", "b", BorrowKind.Exclusive),
                new Borrow("left", "a", BorrowKind.Exclusive, ParentLoan: "root-a"),
                new Borrow("right", "b", BorrowKind.Exclusive, ParentLoan: "root-b"),
                new Borrow("leaf", "a", BorrowKind.Shared, Alternatives:
                    [new("a", ParentLoan: "left"), new("b", ParentLoan: "right")]),
                new ReadLoan("leaf", "after")], new OwnershipReturn())
        ]));

        Assert.Equal(new[] { "leaf", "right", "root-b", "left", "root-a" }.Select(name =>
            new OwnershipDiagnostic("OWN2004", $"借用 {name} 尚未建立或已结束。", "before")), result.Diagnostics);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ending_a_parent_still_rejects_repeated_direct_and_wrapped_child_access(bool wrapped)
    {
        OwnershipOperation Access(string site) => wrapped
            ? new AccessThroughLoan("child", new ReadOwner("a"), site)
            : new ReadLoan("child", site);
        var result = OwnershipChecker.Check(new([new("a")],
        [
            new(0, [new Allocate("a", "A"), new Borrow("root", "a", BorrowKind.Exclusive),
                new Borrow("child", "a", BorrowKind.Shared, ParentLoan: "root"), Access("valid"),
                new EndLoan("root"), Access("first"), Access("second")], new OwnershipReturn())
        ]));

        Assert.Equal(new[] { "first", "second" }.Select(site =>
            new OwnershipDiagnostic("OWN2004", "借用 root 尚未建立或已结束。", site)), result.Diagnostics);
    }

    [Fact]
    public void Activation_changes_permissions_after_the_same_parent_chain_was_checked()
    {
        var result = OwnershipChecker.Check(new([new("a")],
        [
            new(0, [new Allocate("a", "A"),
                new Borrow("root", "a", BorrowKind.Exclusive, TwoPhase: true),
                new ReadLoan("root", "reserved"), new ActivateLoan("root"),
                new Borrow("child", "a", BorrowKind.Exclusive, ParentLoan: "root"),
                new WriteLoan("child", "active"), new EndLoan("child"),
                new WriteLoan("root", "parent-resumed")], new OwnershipReturn())
        ]));

        Assert.Equal([new OwnershipDiagnostic("OWN2007", "借用 root 尚未在所有路径激活，不能通过它访问资源。", "reserved")],
            result.Diagnostics);
    }
}
