namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListCopyTo(HirListCopyTo copy)
    {
        var location = copy.Location;
        var source = LowerBorrowPlace(copy.Receiver);
        var sourceLoan = $"copySource{loan++}";
        var targetLoan = $"copyTarget{loan++}";
        current.Instructions.Add(new LirBorrowStart(sourceLoan, source, location));
        var arrayPosition = copy.Arguments.Count == 4 ? 1 : 0;
        var arguments = new Operand[copy.Arguments.Count];
        Place? target = null;
        foreach (var position in copy.ArgumentEvaluationOrder)
        {
            if (position == arrayPosition)
            {
                target = LowerBorrowPlace(copy.Arguments[position]);
                current.Instructions.Add(new LirBorrowStart(targetLoan, target, location, ParameterMode.Ref, TwoPhase: true));
            }
            else arguments[position] = LowerExpression(copy.Arguments[position]);
        }
        current.Instructions.Add(new LirBorrowActivate(targetLoan, location));
        var element = ((ListTypeSymbol)source.Type).ElementType;
        var from = Temporary(new SpanTypeSymbol(element, true), location);
        var to = Temporary(new SpanTypeSymbol(element, false), location);
        var range = arguments.Length == 4;
        current.Instructions.Add(new LirNewView(from, source with { ThroughLoan = sourceLoan },
            range ? arguments[0] : Operand.Int(0), range ? arguments[3] : null, location));
        current.Instructions.Add(new LirNewView(to, target! with { ThroughLoan = targetLoan },
            arguments.Length == 1 ? Operand.Int(0) : arguments[range ? 2 : 1], null, location));
        current.Instructions.Add(new LirSpanCopy(null,
            new(from, [], sourceLoan, Provenance: source.Canonical), new(to, [], targetLoan, Provenance: target!.Canonical), location));
        current.Instructions.Add(new LirBorrowEnd(targetLoan, location));
        current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
