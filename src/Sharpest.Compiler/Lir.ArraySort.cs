namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerArraySort(HirSort sort)
    {
        var location = sort.Location;
        var reservation = $"arraySort{loan++}";
        Place? target = null;
        Operand index = Operand.Int(0);
        Operand? count = null, comparison = null;
        foreach (var position in sort.ArgumentEvaluationOrder!)
            switch (position)
            {
                case -1:
                    target = LowerBorrowPlace(sort.Receiver);
                    current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
                    break;
                case 0: index = LowerExpression(sort.Index!); break;
                case 1: count = LowerExpression(sort.Count!); break;
                case 2: comparison = LowerExpression(sort.Comparison!); break;
            }
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        var element = ((ArrayTypeSymbol)target!.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, false), location);
        current.Instructions.Add(new LirNewView(view, target with { ThroughLoan = reservation }, index, count, location));
        current.Instructions.Add(new LirSpanSort(new(view, [], reservation, Provenance: target.Canonical), location, comparison, Comparable: sort.Comparable));
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
