namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerSort(HirSort sort)
    {
        if (sort.Receiver.Type is ArrayTypeSymbol) return LowerArraySort(sort);
        var target = LowerBorrowPlace(sort.Receiver);
        if (target.Type is SpanTypeSymbol)
        {
            var comparison = sort.Comparison is null ? (Operand?)null : LowerExpression(sort.Comparison);
            current.Instructions.Add(new LirSpanSort(target, sort.Location, comparison, sort.Compare, sort.Comparable));
        }
        else
        {
            var reservation = $"sort{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, target, sort.Location, ParameterMode.Ref, TwoPhase: true));
            Operand index = Operand.Int(0);
            Operand? count = null, comparison = null;
            if (sort.Index is not null)
            {
                foreach (var position in sort.ArgumentEvaluationOrder!)
                    switch (position)
                    {
                        case 0: index = LowerExpression(sort.Index); break;
                        case 1: count = LowerExpression(sort.Count!); break;
                        case 2 when sort.Comparison is not null: comparison = LowerExpression(sort.Comparison); break;
                    }
            }
            else if (sort.Comparison is not null) comparison = LowerExpression(sort.Comparison);
            current.Instructions.Add(new LirBorrowActivate(reservation, sort.Location));
            target = target with { ThroughLoan = reservation };
            var element = ((ListTypeSymbol)target.Type).ElementType;
            var view = Temporary(new SpanTypeSymbol(element, false), sort.Location);
            current.Instructions.Add(new LirNewView(view, target, index, count, sort.Location));
            current.Instructions.Add(new LirSpanSort(new(view, [], reservation, Provenance: target.Canonical), sort.Location, comparison, sort.Compare, sort.Comparable));
            current.Instructions.Add(new LirBorrowEnd(reservation, sort.Location));
        }
        return new(TypeSymbol.Void, null, 0);
    }
}
