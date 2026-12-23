using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class AddressReservationTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Valid("payload-write", Address("0.0"), new WriteOwner("a", Path: "0.0"), new EndLoan("address"));
        yield return Valid("sibling-move", Address("0.0"), new TakeField("a", "1", "b"), new EndLoan("address"));
        yield return Valid("destination-move", Address("0"), new TakeField("a", "0", "b"), new EndLoan("address"), new InitializeField("a", "0"));
        yield return Valid("destination-already-empty", new TakeField("a", "0", "b"), Address("0"), new EndLoan("address"), new InitializeField("a", "0"));
        yield return Valid("payload-ref-call", Address("0.0"), new Borrow("ref", "a", BorrowKind.Exclusive, Path: "0.0", TwoPhase: true),
            new ActivateLoan("ref"), new WriteLoan("ref"), new EndLoan("ref"), new EndLoan("address"));
        yield return Valid("destination-ref-call", Address("0"), new Borrow("ref", "a", BorrowKind.Exclusive, Path: "0", TwoPhase: true),
            new ActivateLoan("ref"), new WriteLoan("ref"), new EndLoan("ref"), new EndLoan("address"));
        yield return Valid("root-slot-address", Address(""), new Move("a", "b"), new EndLoan("address"));
        yield return Invalid("replace-root", "OWN2002", Address("0"), new Allocate("a", "B"), new EndLoan("address"));
        yield return Invalid("move-root", "OWN2002", Address("0.0"), new Move("a", "b"), new EndLoan("address"));
        yield return Invalid("drop-root", "OWN2002", Address("0.0"), new DropOwner("a"), new EndLoan("address"));
        yield return Invalid("move-ancestor", "OWN2002", Address("0.0"), new TakeField("a", "0", "b"), new EndLoan("address"));
        yield return Invalid("replace-ancestor", "OWN2002", Address("0.0"), new InitializeField("a", "0"), new EndLoan("address"));
        yield return Invalid("ancestor-ref-call", "OWN2002", Address("0.0"), new Borrow("ref", "a", BorrowKind.Exclusive, Path: "0", TwoPhase: true),
            new ActivateLoan("ref"), new EndLoan("ref"), new EndLoan("address"));
        yield return Invalid("missing-ancestor", "OWN2001", new TakeField("a", "0", "b"), Address("0.0"), new EndLoan("address"));
        yield return Invalid("value-read-empty-field", "OWN2001", new TakeField("a", "0", "b"), Address("0"), new ReadOwner("a", Path: "0"), new EndLoan("address"));
        yield return Invalid("shared-freeze", "OWN2002", new Borrow("in", "a", BorrowKind.Shared), Address("0.0"),
            new InitializeField("a", "0.0"), new EndLoan("address"), new EndLoan("in"));
        yield return Invalid("address-is-not-value-loan", "OWN0001", Address("0"), new ReadLoan("address"));
        yield return Invalid("address-is-not-write-loan", "OWN0001", Address("0"), new WriteLoan("address"));
        yield return Invalid("address-cannot-be-exclusive", "OWN0001", new Borrow("address", "a", BorrowKind.Exclusive, Path: "0", AddressOnly: true));
        yield return Invalid("address-cannot-be-staged", "OWN0001", new Borrow("address", "a", BorrowKind.Exclusive, Path: "0", AddressOnly: true, TwoPhase: true));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Only_ancestor_handles_are_pinned(string name, OwnershipOperation[] operations, string? error)
    {
        _ = name;
        var program = Graph(new OwnershipBlock(0, [new Allocate("a", "A"), .. operations], new OwnershipReturn()));
        var result = OwnershipChecker.Check(program);
        if (error is null) Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        else Assert.Contains(result.Diagnostics, d => d.Code == error);
        Assert.Throws<InvalidOperationException>(() => ResourceTrace.Run(program)); // Field graphs use the independent HIR executor.
    }

    [Fact]
    public void Conditional_ancestor_change_is_rejected_before_an_address_is_used()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Address("0.0")], new OwnershipBranch("replace", 1, 2)),
            new(1, [new InitializeField("a", "0", "replace")], new OwnershipGoto(3)),
            new(2, [new InitializeField("a", "1")], new OwnershipGoto(3)),
            new(3, [new EndLoan("address"), new InitializeField("a", "0.0")], new OwnershipReturn()));
        Assert.Contains(OwnershipChecker.Check(program).Diagnostics, d => d.Code == "OWN2002" && d.Site == "replace");
    }

    [Fact]
    public void Loop_can_mutate_payload_while_the_address_is_reserved()
    {
        var program = Graph(
            new(0, [new Allocate("a", "A"), Address("0.0")], new OwnershipGoto(1)),
            new(1, [new InitializeField("a", "0.0")], new OwnershipBranch("again", 1, 2)),
            new(2, [new EndLoan("address"), new InitializeField("a", "0.0")], new OwnershipReturn()));
        Assert.True(OwnershipChecker.Check(program).Success);
    }

    [Fact]
    public void Inline_struct_storage_survives_whole_value_moves()
    {
        var program = new OwnershipProgram([new("a", [new("0", IsHandle: true), new("0.0"), new("1")]), new("b")],
            [new(0, [new Allocate("a", "A"), Address("1"), new Move("a", "b"), new EndLoan("address"),
                new InitializeField("a", "1"), new ReadOwner("a", Path: "1")], new OwnershipReturn())]);
        Assert.True(OwnershipChecker.Check(program).Success);
    }

    private static Borrow Address(string path) => new("address", "a", BorrowKind.Shared, Path: path, AddressOnly: true);
    private static OwnershipProgram Graph(params OwnershipBlock[] blocks) => new(
        [new("a", [new("", IsHandle: true), new("0", IsHandle: true), new("0.0"),
            new("1", IsHandle: true), new("1.0"), new("2")]), new("b")], blocks);
    private static object[] Valid(string name, params OwnershipOperation[] operations) => [name, operations, null!];
    private static object[] Invalid(string name, string error, params OwnershipOperation[] operations) => [name, operations, error];
}
