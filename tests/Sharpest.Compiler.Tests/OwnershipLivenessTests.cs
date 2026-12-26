using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnershipLivenessTests
{
    [Theory]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(32, false)]
    [InlineData(32, true)]
    public void Reborrows_remain_live_across_reverse_ordered_blocks_and_loop_backedges(int length, bool conflict)
    {
        var blocks = new List<OwnershipBlock>
        {
            new(0, [new Allocate("a", "A"), new Borrow("root", "a", BorrowKind.Exclusive),
                new Borrow("child", "a", BorrowKind.Shared, ParentLoan: "root")], new OwnershipGoto(1))
        };
        for (var id = length; id >= 1; id--)
            blocks.Add(new(id, id == 1 && conflict ? [new WriteOwner("a", "conflict")] : [],
                id == length ? new OwnershipBranch("repeat", 1, length + 1) : new OwnershipGoto(id + 1)));
        blocks.Add(new(length + 1, [new ReadLoan("child"), new EndLoan("child"), new EndLoan("root"),
            new WriteOwner("a", "after-end")], new OwnershipReturn()));

        var result = OwnershipChecker.Check(new([new("a")], blocks));
        if (conflict)
        {
            Assert.False(result.Success);
            Assert.Contains(result.Diagnostics, d => d.Code == "OWN2002" && d.Site == "conflict");
            Assert.All(result.Diagnostics, d => Assert.Equal("conflict", d.Site));
        }
        else Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData(null)]
    public void Conditional_reborrow_keeps_both_parent_chains_until_its_last_use(string? modified)
    {
        OwnershipOperation[] access = modified is null ? [] : [new WriteOwner(modified, "conflict")];
        var result = OwnershipChecker.Check(new([new("a"), new("b")],
        [
            new(0, [new Allocate("a", "A"), new Allocate("b", "B"),
                new Borrow("left", "a", BorrowKind.Exclusive), new Borrow("right", "b", BorrowKind.Exclusive),
                new Borrow("selected", "a", BorrowKind.Shared, Alternatives:
                    [new("a", ParentLoan: "left"), new("b", ParentLoan: "right")])], new OwnershipGoto(1)),
            new(1, access, new OwnershipGoto(2)),
            new(2, [new ReadLoan("selected"), new WriteOwner("a", "after-use-a"),
                new WriteOwner("b", "after-use-b")], new OwnershipReturn())
        ]));
        if (modified is null) Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        else
        {
            Assert.Contains(result.Diagnostics, d => d.Code == "OWN2002" && d.Site == "conflict");
            Assert.All(result.Diagnostics, d => Assert.Equal("conflict", d.Site));
        }
    }

    [Fact]
    public void Repeated_checks_with_the_same_loan_names_keep_function_local_parent_chains()
    {
        foreach (var owner in new[] { "a", "b", "a" })
        {
            var other = owner == "a" ? "b" : "a";
            var result = OwnershipChecker.Check(new([new("a"), new("b")],
            [
                new(0, [new Allocate("a", "A"), new Allocate("b", "B"),
                    new Borrow("root", owner, BorrowKind.Exclusive),
                    new Borrow("child", owner, BorrowKind.Shared, ParentLoan: "root"),
                    new WriteOwner(other), new ReadLoan("child"), new WriteOwner(owner)], new OwnershipReturn())
            ]));
            Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        }
    }
}
