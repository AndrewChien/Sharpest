namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerArrayCopy(HirArrayCopy copy)
    {
        var location = copy.Location;
        var sourceLoan = $"arrayCopySource{loan++}";
        var targetLoan = copy.Self ? sourceLoan : $"arrayCopyTarget{loan++}";
        var targetPosition = copy.Arguments.Count == 3 ? 1 : 2;
        var arguments = new Operand[copy.Arguments.Count];
        Place? source = null, target = null;
        var selfReserved = false;
        foreach (var position in copy.ArgumentEvaluationOrder)
        {
            if (position == 0 || position == targetPosition)
            {
                var place = LowerBorrowPlace(copy.Arguments[position]);
                if (position == 0) source = place;
                else target = place;
                if (copy.Self)
                {
                    if (!selfReserved)
                        current.Instructions.Add(new LirBorrowStart(targetLoan, place, location, ParameterMode.Ref, TwoPhase: true));
                    selfReserved = true;
                }
                else if (position == 0) current.Instructions.Add(new LirBorrowStart(sourceLoan, place, location));
                else current.Instructions.Add(new LirBorrowStart(targetLoan, place, location, ParameterMode.Ref, TwoPhase: true));
            }
            else arguments[position] = LowerExpression(copy.Arguments[position]);
        }
        current.Instructions.Add(new LirBorrowActivate(targetLoan, location));
        var element = ((ArrayTypeSymbol)source!.Type).ElementType;
        var from = Temporary(new SpanTypeSymbol(element, true), location);
        var to = Temporary(new SpanTypeSymbol(element, false), location);
        var length = arguments[^1];
        current.Instructions.Add(new LirNewView(from, source with { ThroughLoan = sourceLoan },
            arguments.Length == 3 ? Operand.Int(0) : arguments[1], length, location));
        current.Instructions.Add(new LirNewView(to, target! with { ThroughLoan = targetLoan },
            arguments.Length == 3 ? Operand.Int(0) : arguments[3], length, location));
        current.Instructions.Add(new LirSpanCopy(null,
            new(from, [], sourceLoan, Provenance: source.Canonical), new(to, [], targetLoan, Provenance: target!.Canonical), location));
        current.Instructions.Add(new LirBorrowEnd(targetLoan, location));
        if (!copy.Self) current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
