namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListGetRange(HirListGetRange copy)
    {
        var location = copy.Location;
        var source = LowerBorrowPlace(copy.Receiver);
        var sourceLoan = $"getRange{loan++}";
        current.Instructions.Add(new LirBorrowStart(sourceLoan, source, location));
        source = source with { ThroughLoan = sourceLoan };
        var arguments = new Operand[2];
        foreach (var position in copy.ArgumentEvaluationOrder)
            arguments[position] = LowerExpression(copy.Arguments[position]);
        var view = Temporary(new SpanTypeSymbol(((ListTypeSymbol)copy.Type).ElementType, true), location);
        // Validate the Count-bounded range after all arguments and before allocating.
        current.Instructions.Add(new LirNewView(view, source, arguments[0], arguments[1], location));
        var result = Temporary(copy.Type, location);
        current.Instructions.Add(new LirNewList(result, arguments[1], location));
        // The fresh target has no aliases and enough capacity for one bulk append.
        current.Instructions.Add(new LirListAddRange(new(result, []),
            new(view, [], sourceLoan, Provenance: source.Canonical), location));
        current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        return Operand.From(result);
    }
}
