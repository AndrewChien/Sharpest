namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerTupleComparison(HirTupleComparison comparison)
        => LowerSnapshots(comparison.Snapshots, comparison.Result, comparison.Location);

    private Operand LowerSnapshots(IReadOnlyList<HirDeclare> snapshots, HirExpression expression, SourceLocation location)
        => LowerSnapshots(snapshots, expression, location, LowerExpression);

    private T LowerSnapshots<T>(IReadOnlyList<HirDeclare> snapshots, HirExpression expression, SourceLocation location,
        Func<HirExpression, T> lower)
    {
        scopes.Add([]);
        foreach (var snapshot in snapshots)
        {
            if (snapshot.Initializer is HirBorrowArgument borrowed)
            {
                var source = LowerBorrowPlace(borrowed.Value);
                var id = $"compare{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, source, snapshot.Location));
                references.Add(snapshot.Variable.Id, source with { ThroughLoan = id });
            }
            else if (snapshot.Variable.Type.IsBorrowedValue)
            {
                var source = LowerView(snapshot.Initializer!);
                var slot = AddVariable(snapshot.Variable);
                current.Instructions.Add(new LirStorageLive(slot, snapshot.Location));
                current.Instructions.Add(new LirViewCopy(slot, Operand.From(source.Value), snapshot.Location));
                views.Add(snapshot.Variable.Id, BorrowView(slot, ViewPlace(source), slot.Type, snapshot.Location));
            }
            else
            {
                var slot = AddVariable(snapshot.Variable);
                current.Instructions.Add(new LirStorageLive(slot, snapshot.Location));
                Transfer(slot, LowerExpression(snapshot.Initializer!), snapshot.Location);
            }
        }
        var result = lower(expression);
        foreach (var snapshot in snapshots)
        {
            references.Remove(snapshot.Variable.Id);
            views.Remove(snapshot.Variable.Id);
        }
        EndScope(location);
        return result;
    }

    private Place LowerVariantPeek(HirVariantPeek peek)
    {
        var source = LowerBorrowPlace(peek.Receiver);
        var address = new ReferenceValue(reference++, peek.Type);
        current.Instructions.Add(new LirVariantAddress(address, source, peek.Tag, peek.Location));
        return source with { AddressReference = address, ReferenceDepth = source.Fields.Count,
            ElementDepth = source.Fields.Count, Provenance = source };
    }
}
