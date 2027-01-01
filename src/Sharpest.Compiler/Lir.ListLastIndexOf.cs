namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListLastIndexOf(HirListLastIndexOf search)
    {
        var location = search.Location;
        var target = LowerBorrowPlace(search.Receiver);
        var reservation = $"lastIndex{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location));
        target = target with { ThroughLoan = reservation };
        var arguments = new Operand[search.Arguments.Count];
        foreach (var position in search.ArgumentEvaluationOrder) arguments[position] = LowerExpression(search.Arguments[position]);
        var length = SequenceLength(target, location);
        // The two-argument overload checks index < Count even when Count is zero.
        if (arguments.Length == 2)
        {
            var invalid = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(invalid, arguments[1], BinaryOperator.GreaterOrEqual, length, location));
            var check = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirUnary(check, UnaryOperator.PanicIfTrue, Operand.From(invalid), location));
        }
        var result = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirCopy(result, Operand.Int(-1), location));
        var empty = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(empty, length, BinaryOperator.Equal, Operand.Int(0), location));
        var query = NewBlock();
        var after = NewBlock();
        current.Terminator = new LirBranch(Operand.From(empty), after.Id, query.Id, location);
        current = query;
        var start = arguments.Length > 1 ? arguments[1] : Subtract(length, Operand.Int(1), location);
        var element = ((ListTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, true), location);
        current.Instructions.Add(new LirNewView(view, target, start, arguments.Length == 3 ? arguments[2] : null, location, ReverseRange: true));
        var source = new Place(view, [], reservation, Provenance: target.Canonical);
        var relative = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirIndexOfAny(relative, source, arguments[0], arguments[0], location, Equality: search.Equality, Single: true, Reverse: true));
        var found = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(found, Operand.From(relative), BinaryOperator.GreaterOrEqual, Operand.Int(0), location));
        var hit = NewBlock();
        current.Terminator = new LirBranch(Operand.From(found), hit.Id, after.Id, location);
        current = hit;
        var end = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirBinary(end, start, BinaryOperator.Add, Operand.Int(1), location));
        var baseIndex = Subtract(Operand.From(end), SequenceLength(source, location), location);
        current.Instructions.Add(new LirBinary(result, baseIndex, BinaryOperator.Add, Operand.From(relative), location));
        Goto(after, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(result);
    }
}
