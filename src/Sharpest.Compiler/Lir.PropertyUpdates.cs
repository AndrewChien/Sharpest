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
        if (update.Index is { } index)
        {
            var slot = AddVariable(index);
            current.Instructions.Add(new LirStorageLive(slot, location));
            Transfer(slot, LowerExpression(update.Target.Index!), location);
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
        var result = CopyToTemporary(LowerExpression(update.Update), location);
        Activate();
        LowerExpression(update.Setter);
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        if (update.Receiver is { } saved) references.Remove(saved.Id);
        EndScope(location);
        return result;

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
