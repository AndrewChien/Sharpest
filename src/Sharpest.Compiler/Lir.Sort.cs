namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerSort(HirSort sort)
    {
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
            var comparison = sort.Comparison is null ? (Operand?)null : LowerExpression(sort.Comparison);
            current.Instructions.Add(new LirBorrowActivate(reservation, sort.Location));
            target = target with { ThroughLoan = reservation };
            var element = ((ListTypeSymbol)target.Type).ElementType;
            var view = Temporary(new SpanTypeSymbol(element, false), sort.Location);
            current.Instructions.Add(new LirNewView(view, target, Operand.Int(0), null, sort.Location));
            current.Instructions.Add(new LirSpanSort(new(view, [], reservation, Provenance: target.Canonical), sort.Location, comparison, sort.Compare, sort.Comparable));
            current.Instructions.Add(new LirBorrowEnd(reservation, sort.Location));
        }
        return new(TypeSymbol.Void, null, 0);
    }
}
