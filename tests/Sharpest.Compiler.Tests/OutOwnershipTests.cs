using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OutOwnershipTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Output_can_initialize_empty_or_existing_storage(bool initialized)
    {
        var operations = new List<OwnershipOperation>();
        if (initialized) operations.Add(new Allocate("a", "A"));
        operations.AddRange([Output(), new ActivateLoan("out"),
            new AccessThroughLoan("out", new InitializeField("a", "")), new EndLoan("out"), new ReadOwner("a")]);
        AssertValid(operations);
    }

    [Theory]
    [InlineData("uninitialized-read")]
    [InlineData("uninitialized-write")]
    [InlineData("before-activation")]
    [InlineData("shared-output")]
    [InlineData("unstaged-output")]
    [InlineData("address-output")]
    [InlineData("missing-ancestor")]
    [InlineData("conflicting-read")]
    public void Output_requires_exclusive_activation_valid_ancestors_and_initialization(string name)
    {
        OwnershipOperation[] operations = name switch
        {
            "uninitialized-read" => [Output(), new ActivateLoan("out"), new ReadLoan("out")],
            "uninitialized-write" => [Output(), new ActivateLoan("out"), new WriteLoan("out")],
            "before-activation" => [Output(), new AccessThroughLoan("out", new InitializeField("a", ""))],
            "shared-output" => [Output() with { Kind = BorrowKind.Shared }],
            "unstaged-output" => [Output() with { TwoPhase = false }],
            "address-output" => [Output() with { AddressOnly = true }],
            "missing-ancestor" => [Output("0")],
            _ => [new Allocate("a", "A"), new Borrow("read", "a", BorrowKind.Shared),
                Output(), new ActivateLoan("out"), new ReadLoan("read")]
        };
        Assert.False(OwnershipChecker.Check(Graph(operations)).Success);
    }

    [Fact]
    public void Output_reservation_can_read_an_existing_value_before_activation()
    {
        AssertValid([new Allocate("a", "A"), Output(), new ReadOwner("a"), new ActivateLoan("out"),
            new AccessThroughLoan("out", new InitializeField("a", "")), new EndLoan("out")]);
    }

    private static Borrow Output(string path = "") =>
        new("out", "a", BorrowKind.Exclusive, Path: path, TwoPhase: true, Output: true);

    private static OwnershipProgram Graph(IEnumerable<OwnershipOperation> operations) =>
        new([new("a", [new("", IsHandle: true), new("0")])], [new(0, operations.ToArray(), new OwnershipReturn())]);

    private static void AssertValid(IEnumerable<OwnershipOperation> operations)
    {
        var result = OwnershipChecker.Check(Graph(operations));
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }
}
