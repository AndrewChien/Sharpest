namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerArrayFill(HirSpanFill fill)
    {
        var location = fill.Location;
        var reservation = $"arrayFill{loan++}";
        Place? target = null;
        Operand value = default, start = Operand.Int(0);
        Operand? count = null;
        foreach (var position in fill.ArgumentEvaluationOrder!)
            switch (position)
            {
                case 0:
                    target = LowerBorrowPlace(fill.Receiver);
                    current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
                    break;
                case 1: value = LowerExpression(fill.Value); break;
                case 2: start = LowerExpression(fill.StartIndex!); break;
                case 3: count = LowerExpression(fill.Count!); break;
            }
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        var element = ((ArrayTypeSymbol)target!.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, false), location);
        current.Instructions.Add(new LirNewView(view, target with { ThroughLoan = reservation }, start, count, location));
        current.Instructions.Add(new LirSpanFill(new(view, [], reservation, Provenance: target.Canonical), value, location));
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
