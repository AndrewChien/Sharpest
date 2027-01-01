namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListRemove(HirListRemove remove)
    {
        var location = remove.Location;
        var target = LowerBorrowPlace(remove.Receiver);
        var reservation = $"remove{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
        var item = LowerExpression(remove.Item);
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        target = target with { ThroughLoan = reservation };

        // This internal view is used only before removal; no view survives the mutation.
        var element = ((ListTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, true), location);
        current.Instructions.Add(new LirNewView(view, target, Operand.Int(0), null, location));
        var index = Temporary(TypeSymbol.Int, location);
        var source = new Place(view, [], reservation, Provenance: target.Canonical);
        current.Instructions.Add(new LirIndexOfAny(index, source, item, item, location, Equality: remove.Equality, Single: true));
        var found = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(found, Operand.From(index), BinaryOperator.GreaterOrEqual, Operand.Int(0), location));

        var matched = NewBlock();
        var after = NewBlock();
        current.Terminator = new LirBranch(Operand.From(found), matched.Id, after.Id, location);
        current = matched;
        current.Instructions.Add(new LirListRemoveAt(target, Operand.From(index), location));
        Goto(after, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(found);
    }
}
