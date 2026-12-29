namespace Sharpest.Ownership;

// Experimental, function-scoped ownership IR. Source spans are stable case/site identifiers for now.
public enum BorrowKind { Shared, Exclusive }
public sealed record OwnerPath(string Path, bool IsHandle = false);
public sealed record OwnerLocal(string Name, IReadOnlyList<OwnerPath>? Paths = null);
public abstract record OwnershipOperation(string Site);
public sealed record Allocate(string Owner, string Resource, string Site = "allocate", bool HandleOnly = false) : OwnershipOperation(Site);
public sealed record Move(string Source, string Target, string Site = "move") : OwnershipOperation(Site);
public sealed record TakeField(string Source, string Path, string Target, string Site = "take-field", bool Conditional = false) : OwnershipOperation(Site);
public sealed record InitializeField(string Owner, string Path, string Site = "initialize-field", bool Conditional = false) : OwnershipOperation(Site);
public sealed record ReadOwner(string Owner, string Site = "read", string Path = "") : OwnershipOperation(Site);
public sealed record CheckInitialized(string Owner, string Site = "check-initialized") : OwnershipOperation(Site);
public sealed record WriteOwner(string Owner, string Site = "write", string Path = "") : OwnershipOperation(Site);
public sealed record DisposeOwner(string Owner, string Site = "dispose") : OwnershipOperation(Site);
public sealed record DropOwner(string Owner, string Site = "drop-if-present") : OwnershipOperation(Site);
public sealed record ResetOwner(string Owner, string Site = "storage-live") : OwnershipOperation(Site);
public sealed record ConsumeOwner(string Owner, string Site = "consume") : OwnershipOperation(Site);
public sealed record BorrowSource(string Owner, string Path = "", string? ParentLoan = null);
// One runtime borrow, with permissions and liveness reserved for every possible source.
public sealed record Borrow(string Loan, string Owner, BorrowKind Kind, string Site = "borrow", string Path = "", bool AddressOnly = false, bool TwoPhase = false, string? ParentLoan = null, bool Output = false,
    IReadOnlyList<BorrowSource>? Alternatives = null) : OwnershipOperation(Site)
{
    public IReadOnlyList<BorrowSource> Sources => Alternatives ?? [new(Owner, Path, ParentLoan)];
}
public sealed record AccessThroughLoan(string Loan, OwnershipOperation Access, string Site = "access-through-loan") : OwnershipOperation(Site);
public sealed record ActivateLoan(string Loan, string Site = "activate-loan") : OwnershipOperation(Site);
public sealed record ReadLoan(string Loan, string Site = "read-loan") : OwnershipOperation(Site);
public sealed record WriteLoan(string Loan, string Site = "write-loan") : OwnershipOperation(Site);
public sealed record EndLoan(string Loan, string Site = "end-loan") : OwnershipOperation(Site);

public abstract record OwnershipTerminator
{
    public abstract IEnumerable<int> Successors { get; }
}
public sealed record OwnershipGoto(int Target) : OwnershipTerminator
{
    public override IEnumerable<int> Successors => [Target];
}
public sealed record OwnershipBranch(string Condition, int WhenTrue, int WhenFalse) : OwnershipTerminator
{
    public override IEnumerable<int> Successors => [WhenTrue, WhenFalse];
}
public sealed record OwnershipReturn : OwnershipTerminator
{
    public override IEnumerable<int> Successors => [];
}
public sealed record OwnershipBlock(int Id, IReadOnlyList<OwnershipOperation> Operations, OwnershipTerminator Terminator);
public sealed record OwnershipProgram(IReadOnlyList<OwnerLocal> Locals, IReadOnlyList<OwnershipBlock> Blocks);
public sealed record OwnershipDiagnostic(string Code, string Message, string Site);
public sealed record OwnershipCheckResult(IReadOnlyList<OwnershipDiagnostic> Diagnostics)
{
    public bool Success => Diagnostics.Count == 0;
}
