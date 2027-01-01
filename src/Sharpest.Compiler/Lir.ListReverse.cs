namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListReverse(HirListReverse reverse)
    {
        var location = reverse.Location;
        var target = LowerBorrowPlace(reverse.Receiver);
        var reservation = $"reverse{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
        var arguments = new Operand[reverse.Arguments.Count];
        foreach (var index in reverse.ArgumentEvaluationOrder) arguments[index] = LowerExpression(reverse.Arguments[index]);
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        target = target with { ThroughLoan = reservation };
        var element = ((ListTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, false), location);
        current.Instructions.Add(new LirNewView(view, target, arguments.Length == 0 ? Operand.Int(0) : arguments[0],
            arguments.Length == 0 ? null : arguments[1], location));
        // The internal view never escapes the active exclusive List loan.
        current.Instructions.Add(new LirSpanReverse(new(view, [], reservation, Provenance: target.Canonical), location));
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
