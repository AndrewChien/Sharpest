namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerArrayReverse(HirArrayReverse reverse)
    {
        var location = reverse.Location;
        var reservation = $"arrayReverse{loan++}";
        var arguments = new Operand[reverse.Arguments.Count];
        Place? target = null;
        foreach (var position in reverse.ArgumentEvaluationOrder)
        {
            if (position == 0)
            {
                target = LowerBorrowPlace(reverse.Arguments[0]);
                current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
            }
            else arguments[position] = LowerExpression(reverse.Arguments[position]);
        }
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        var element = ((ArrayTypeSymbol)target!.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, false), location);
        var range = arguments.Length == 3;
        current.Instructions.Add(new LirNewView(view, target with { ThroughLoan = reservation },
            range ? arguments[1] : Operand.Int(0), range ? arguments[2] : null, location));
        current.Instructions.Add(new LirSpanReverse(new(view, [], reservation, Provenance: target.Canonical), location));
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
