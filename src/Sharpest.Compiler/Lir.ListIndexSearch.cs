namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListIndexSearch(HirListIndexSearch search)
    {
        var location = search.Location;
        var array = search.Receiver.Type is ArrayTypeSymbol;
        Place? selected = null;
        var reservation = $"listIndex{loan++}";
        if (!array)
        {
            selected = LowerBorrowPlace(search.Receiver);
            current.Instructions.Add(new LirBorrowStart(reservation, selected, location));
        }
        var arguments = new Operand[search.Arguments.Count];
        foreach (var position in search.ArgumentEvaluationOrder)
            if (position == -1)
            {
                selected = LowerBorrowPlace(search.Receiver);
                current.Instructions.Add(new LirBorrowStart(reservation, selected, location));
            }
            else arguments[position] = LowerExpression(search.Arguments[position]);
        var target = selected! with { ThroughLoan = reservation };
        var length = search.Reverse ? SequenceLength(target, location) : Operand.Int(0);
        // Two-argument LastIndexOf checks index < Count even when Count is zero.
        if (!array && search.Reverse && arguments.Length == 2)
        {
            var invalid = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(invalid, arguments[1], BinaryOperator.GreaterOrEqual, length, location));
            var check = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirUnary(check, UnaryOperator.PanicIfTrue, Operand.From(invalid), location));
        }
        var result = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirCopy(result, Operand.Int(-1), location));
        var query = NewBlock();
        var after = NewBlock();
        if (search.Reverse)
        {
            var empty = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(empty, length, BinaryOperator.Equal, Operand.Int(0), location));
            var emptyTarget = array ? NewBlock() : after;
            current.Terminator = new LirBranch(Operand.From(empty), emptyTarget.Id, query.Id, location);
            if (array)
            {
                current = emptyTarget;
                if (arguments.Length > 1)
                {
                    var below = Temporary(TypeSymbol.Bool, location);
                    var above = Temporary(TypeSymbol.Bool, location);
                    var invalid = Temporary(TypeSymbol.Bool, location);
                    current.Instructions.Add(new LirBinary(below, arguments[1], BinaryOperator.Less, Operand.Int(-1), location));
                    current.Instructions.Add(new LirBinary(above, arguments[1], BinaryOperator.Greater, Operand.Int(0), location));
                    current.Instructions.Add(new LirBinary(invalid, Operand.From(below), BinaryOperator.BitOr, Operand.From(above), location));
                    var check = Temporary(TypeSymbol.Bool, location);
                    current.Instructions.Add(new LirUnary(check, UnaryOperator.PanicIfTrue, Operand.From(invalid), location));
                }
                if (arguments.Length == 3)
                {
                    var invalid = Temporary(TypeSymbol.Bool, location);
                    current.Instructions.Add(new LirBinary(invalid, arguments[2], BinaryOperator.NotEqual, Operand.Int(0), location));
                    var check = Temporary(TypeSymbol.Bool, location);
                    current.Instructions.Add(new LirUnary(check, UnaryOperator.PanicIfTrue, Operand.From(invalid), location));
                }
                Goto(after, location);
            }
        }
        else Goto(query, location);
        current = query;
        var start = arguments.Length > 1 ? arguments[1] : search.Reverse ? Subtract(length, Operand.Int(1), location) : Operand.Int(0);
        var element = ((SequenceTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, true), location);
        current.Instructions.Add(new LirNewView(view, target, start, arguments.Length == 3 ? arguments[2] : null, location, ReverseRange: search.Reverse));
        var source = new Place(view, [], reservation, Provenance: target.Canonical);
        var relative = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirIndexOfAny(relative, source, arguments[0], arguments[0], location, Equality: search.Equality, Single: true, Reverse: search.Reverse));
        var found = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(found, Operand.From(relative), BinaryOperator.GreaterOrEqual, Operand.Int(0), location));
        var hit = NewBlock();
        current.Terminator = new LirBranch(Operand.From(found), hit.Id, after.Id, location);
        current = hit;
        var baseIndex = start;
        if (search.Reverse)
        {
            var end = Temporary(TypeSymbol.Int, location);
            current.Instructions.Add(new LirBinary(end, start, BinaryOperator.Add, Operand.Int(1), location));
            baseIndex = Subtract(Operand.From(end), SequenceLength(source, location), location);
        }
        current.Instructions.Add(new LirBinary(result, baseIndex, BinaryOperator.Add, Operand.From(relative), location));
        Goto(after, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(result);
    }
}
