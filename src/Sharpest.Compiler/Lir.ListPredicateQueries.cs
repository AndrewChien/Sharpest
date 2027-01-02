namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListPredicateQuery(HirListPredicateQuery query)
    {
        if (query.Kind == ListPredicateQueryKind.FindAll) return LowerListFindAll(query);
        var location = query.Location;
        var reservation = $"query{loan++}";
        Place target = null!;
        void BorrowSource()
        {
            target = LowerBorrowPlace(query.Receiver);
            current.Instructions.Add(new LirBorrowStart(reservation, target, location));
            target = target with { ThroughLoan = reservation };
        }
        if (query.Receiver.Type is not ArrayTypeSymbol) BorrowSource();
        var arguments = new Operand[query.Arguments.Count];
        foreach (var position in query.ArgumentEvaluationOrder)
            if (position == -1) BorrowSource();
            else arguments[position] = LowerExpression(query.Arguments[position]);
        var reverse = query.Kind is ListPredicateQueryKind.FindLast or ListPredicateQueryKind.FindLastIndex;
        var returnsValue = query.Kind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast;
        var returnsIndex = query.Kind is ListPredicateQueryKind.FindIndex or ListPredicateQueryKind.FindLastIndex;
        var start = arguments.Length > 1 ? arguments[0] : reverse
            ? Subtract(SequenceLength(target, location), Operand.Int(1), location) : Operand.Int(0);
        Operand? requestedCount = arguments.Length > 2 ? arguments[1] : null;
        var element = ((SequenceTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, true), location);
        // Reverse ranges use an inclusive end; view storage remains in forward element order.
        current.Instructions.Add(new LirNewView(view, target, start, requestedCount, location, ReverseRange: reverse));
        var source = new Place(view, [], reservation, Provenance: target.Canonical);
        var count = SequenceLength(source, location);
        var index = Temporary(TypeSymbol.Int, location);
        var result = Temporary(query.Type, location);
        var all = query.Kind == ListPredicateQueryKind.TrueForAll;
        Operand baseIndex = start;
        if (reverse && returnsIndex)
        {
            var end = Temporary(TypeSymbol.Int, location);
            current.Instructions.Add(new LirBinary(end, start, BinaryOperator.Add, Operand.Int(1), location));
            baseIndex = Subtract(Operand.From(end), count, location);
        }
        if (reverse) current.Instructions.Add(new LirCopy(index, Subtract(count, Operand.Int(1), location), location));
        else current.Instructions.Add(new LirDefault(index, location));
        if (returnsValue) current.Instructions.Add(new LirDefault(result, location));
        else current.Instructions.Add(new LirCopy(result, returnsIndex ? Operand.Int(-1) : Operand.Bool(all), location));
        var test = NewBlock();
        var body = NewBlock();
        var decisive = NewBlock();
        var advance = NewBlock();
        var after = NewBlock();
        Goto(test, location);
        current = test;
        var more = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(more, Operand.From(index), reverse ? BinaryOperator.GreaterOrEqual : BinaryOperator.Less,
            reverse ? Operand.Int(0) : count, location));
        current.Terminator = new LirBranch(Operand.From(more), body.Id, after.Id, location);
        current = body;
        var address = new ReferenceValue(reference++, element);
        current.Instructions.Add(new LirElementAddress(address, source, Operand.From(index), location, BoundsProven: true));
        var item = Load(source with { AddressReference = address, ReferenceDepth = source.Fields.Count, ElementDepth = source.Fields.Count }, location);
        var matched = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirCall(matched, ((DelegateTypeSymbol)query.Arguments[^1].Type).Invoke,
            [new LirArgument(item)], location, Callable: arguments[^1]));
        current.Terminator = new LirBranch(Operand.From(matched), all ? advance.Id : decisive.Id, all ? decisive.Id : advance.Id, location);
        current = decisive;
        if (returnsValue) current.Instructions.Add(new LirCopy(result, item, location));
        else if (returnsIndex)
            current.Instructions.Add(new LirBinary(result, baseIndex, BinaryOperator.Add, Operand.From(index), location));
        else current.Instructions.Add(new LirCopy(result, Operand.Bool(!all), location));
        Goto(after, location);
        current = advance;
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(reverse ? -1 : 1), location));
        Goto(test, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(result);
    }
}
