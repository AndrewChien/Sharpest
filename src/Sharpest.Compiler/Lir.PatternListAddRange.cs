namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerPatternListAddRange(HirPatternListAddRange add)
    {
        var location = add.Location;
        var target = LowerBorrowPlace(add.Receiver);
        var reservation = $"patternRange{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase:true));
        if (add.Source.Type.IsBorrowedValue) views.Add(add.Input.Id, LowerView(add.Source));
        else references.Add(add.Input.Id, LowerBorrowPlace(add.Source));
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        references.Add(add.Target.Id, target with { ThroughLoan = reservation });
        // Inner declarations and loop conditions end expressions. Keep the
        // receiver, source and enclosing owners alive across those boundaries.
        var enclosingOwners = expressionOwners.ToArray();
        expressionOwners.Clear();
        LowerStatement(add.Body);
        expressionOwners.InsertRange(0, enclosingOwners);
        references.Remove(add.Target.Id);
        if (add.Source.Type.IsBorrowedValue) views.Remove(add.Input.Id);
        else references.Remove(add.Input.Id);
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
