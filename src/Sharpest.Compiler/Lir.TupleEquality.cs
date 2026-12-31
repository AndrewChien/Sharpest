namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerTupleComparison(HirTupleComparison comparison)
    {
        scopes.Add([]);
        foreach (var snapshot in comparison.Snapshots)
        {
            if (snapshot.Initializer is HirBorrowArgument borrowed)
            {
                var source = LowerBorrowPlace(borrowed.Value);
                var id = $"compare{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, source, snapshot.Location));
                references.Add(snapshot.Variable.Id, source with { ThroughLoan = id });
            }
            else
            {
                var slot = AddVariable(snapshot.Variable);
                current.Instructions.Add(new LirStorageLive(slot, snapshot.Location));
                Transfer(slot, LowerExpression(snapshot.Initializer!), snapshot.Location);
            }
        }
        var result = LowerExpression(comparison.Result);
        foreach (var snapshot in comparison.Snapshots) references.Remove(snapshot.Variable.Id);
        EndScope(comparison.Location);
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
