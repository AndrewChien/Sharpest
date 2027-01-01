namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerPropertyUpdate(HirPropertyUpdate update)
    {
        var location = update.Location;
        scopes.Add([]);
        Place? receiver = null;
        string? reservation = null;
        if (update.Receiver is { } capture)
        {
            receiver = LowerBorrowPlace(update.Target.Receiver!);
            reservation = Reserve();
            references.Add(capture.Id, receiver);
        }
        foreach (var position in update.Target.IndexEvaluationOrder ?? Enumerable.Range(0, update.Indices.Count).ToArray())
        {
            var slot = AddVariable(update.Indices[position]);
            current.Instructions.Add(new LirStorageLive(slot, location));
            Transfer(slot, LowerExpression(update.Target.Indices[position]), location);
        }
        Activate();
        var previous = AddVariable(update.Previous.Variable);
        current.Instructions.Add(new LirStorageLive(previous, location));
        Transfer(previous, LowerExpression(update.Previous.Initializer!), location);
        if (reservation is not null)
        {
            // The getter's reborrow has ended. A fresh reservation permits RHS reads
            // while keeping the same receiver address protected until the setter.
            current.Instructions.Add(new LirBorrowEnd(reservation, location));
            reservation = Reserve();
            references[update.Receiver!.Id] = receiver!;
        }
        Slot? result = update.Type.IsCopy ? Temporary(update.Type, location) : null;
        LirBlock? join = null;
        if (update.OnlyWhenNull)
        {
            var present = NewBlock();
            var missing = NewBlock();
            join = NewBlock();
            var test = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirVariantTest(test, new Place(previous, []), 1, location));
            current.Terminator = new LirBranch(Operand.From(test), present.Id, missing.Id, location);
            current = present;
            if (result is not null)
            {
                if (update.Type == previous.Type) Transfer(result, Operand.From(previous), location);
                else current.Instructions.Add(new LirVariantUnwrap(result, Operand.From(previous), 1, location));
            }
            Goto(join, location);
            current = missing;
        }
        if (result is not null) Transfer(result, LowerExpression(update.Update), location);
        else LowerCoalesceAssignment((HirCoalesceAssign)update.Update);
        Activate();
        LowerExpression(update.Setter);
        if (join is not null)
        {
            Goto(join, location);
            current = join;
        }
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        if (update.Receiver is { } saved) references.Remove(saved.Id);
        EndScope(location);
        return result is null ? new(TypeSymbol.Void, null, 0) : Operand.From(result);

        string Reserve()
        {
            var id = $"property{loan++}";
            current.Instructions.Add(new LirBorrowStart(id, receiver!, location, ParameterMode.Ref, TwoPhase: true));
            return id;
        }

        void Activate()
        {
            if (reservation is null) return;
            current.Instructions.Add(new LirBorrowActivate(reservation, location));
            references[update.Receiver!.Id] = receiver! with { ThroughLoan = reservation };
        }
    }
}
