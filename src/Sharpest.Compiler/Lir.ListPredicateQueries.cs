namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListPredicateQuery(HirListPredicateQuery query)
    {
        var location = query.Location;
        var target = LowerBorrowPlace(query.Receiver);
        var reservation = $"query{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location));
        target = target with { ThroughLoan = reservation };
        var arguments = new Operand[query.Arguments.Count];
        foreach (var position in query.ArgumentEvaluationOrder) arguments[position] = LowerExpression(query.Arguments[position]);
        var start = arguments.Length > 1 ? arguments[0] : Operand.Int(0);
        Operand? requestedCount = arguments.Length > 2 ? arguments[1] : null;
        var element = ((ListTypeSymbol)target.Type).ElementType;
        var view = Temporary(new SpanTypeSymbol(element, true), location);
        // Existing view construction checks start and count without overflowing start + count.
        current.Instructions.Add(new LirNewView(view, target, start, requestedCount, location));
        var source = new Place(view, [], reservation, Provenance: target.Canonical);
        var count = SequenceLength(source, location);
        var index = Temporary(TypeSymbol.Int, location);
        var result = Temporary(query.Type, location);
        var all = query.Kind == ListPredicateQueryKind.TrueForAll;
        current.Instructions.Add(new LirDefault(index, location));
        current.Instructions.Add(new LirCopy(result, query.Kind == ListPredicateQueryKind.FindIndex ? Operand.Int(-1) : Operand.Bool(all), location));
        var test = NewBlock();
        var body = NewBlock();
        var decisive = NewBlock();
        var advance = NewBlock();
        var after = NewBlock();
        Goto(test, location);
        current = test;
        var more = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(more, Operand.From(index), BinaryOperator.Less, count, location));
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
        if (query.Kind == ListPredicateQueryKind.FindIndex)
            current.Instructions.Add(new LirBinary(result, start, BinaryOperator.Add, Operand.From(index), location));
        else current.Instructions.Add(new LirCopy(result, Operand.Bool(!all), location));
        Goto(after, location);
        current = advance;
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), location));
        Goto(test, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(result);
    }
}
