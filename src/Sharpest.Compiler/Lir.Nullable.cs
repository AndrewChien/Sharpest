namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Place LowerCoalesceAssignment(HirCoalesceAssign assignment)
    {
        var location = assignment.Location;
        var target = LowerPlace(assignment.Target);
        var present = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirVariantTest(present, target, 1, location));
        var missing = NewBlock();
        var join = NewBlock();
        current.Terminator = new LirBranch(Operand.From(present), join.Id, missing.Id, location);
        current = missing;
        string? reservation = null;
        if (target.Sources.Any(p => p.HasElementSource || p.Fields.Count != 0 && !p.Root.Type.IsCopy))
        {
            reservation = $"assign{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, target, location, AddressOnly: !target.HasElementSource));
        }
        var value = LowerExpression(assignment.Value);
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        if (target.Fields.Count == 0 && target.ElementDepth is null && !target.Type.IsCopy && target.ThroughLoan is null && target.AddressReference is null)
            Transfer(target.Root, value, location);
        else current.Instructions.Add(new LirStore(target, value, location));
        Goto(join, location);
        current = join;
        return target;
    }

    private Place LowerCoalesceResultPlace(HirCoalesceAssign assignment)
    {
        var source = LowerCoalesceAssignment(assignment);
        if (assignment.Type == assignment.Target.Type)
            return assignment.Target is HirField { IsPropertySetTarget: true }
                ? BorrowPropertyValue(source, assignment.Location) : source;
        // A payload observation carries the whole nullable's provenance and a
        // shared loan. It cannot become a second owner or outlive replacement.
        var id = $"coalesce{loan++}";
        current.Instructions.Add(new LirBorrowStart(id, source, assignment.Location));
        source = source with { ThroughLoan = id };
        var snapshot = new Slot(slots.Count, $"$peek{slots.Count}", assignment.Type, assignment.Location, Mode: ParameterMode.In);
        slots.Add(snapshot);
        current.Instructions.Add(new LirVariantPeek(snapshot, source, 1, assignment.Location));
        return new(snapshot, [], ThroughLoan: id, Provenance: source);
    }
}
