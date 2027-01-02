namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListFindAll(HirListPredicateQuery query)
    {
        var location = query.Location;
        var reservation = $"findAll{loan++}";
        Place source = null!;
        Operand match = default;
        void BorrowSource()
        {
            source = LowerBorrowPlace(query.Receiver);
            current.Instructions.Add(new LirBorrowStart(reservation, source, location));
            source = source with { ThroughLoan = reservation };
        }
        if (query.Receiver.Type is not ArrayTypeSymbol) BorrowSource();
        foreach (var position in query.ArgumentEvaluationOrder)
            if (position == -1) BorrowSource();
            else match = LowerExpression(query.Arguments[position]);
        var count = SequenceLength(source, location);
        var result = Temporary(query.Type, location);
        current.Instructions.Add(new LirNewList(result, Operand.Int(0), location));
        var index = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirDefault(index, location));
        var test = NewBlock();
        var body = NewBlock();
        var append = NewBlock();
        var advance = NewBlock();
        var after = NewBlock();
        Goto(test, location);
        current = test;
        var more = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(more, Operand.From(index), BinaryOperator.Less, count, location));
        current.Terminator = new LirBranch(Operand.From(more), body.Id, after.Id, location);
        current = body;
        var element = ((ListTypeSymbol)query.Type).ElementType;
        var address = new ReferenceValue(reference++, element);
        current.Instructions.Add(new LirElementAddress(address, source, Operand.From(index), location, BoundsProven: true));
        var item = Load(source with { AddressReference = address, ReferenceDepth = source.Fields.Count, ElementDepth = source.Fields.Count }, location);
        var matched = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirCall(matched, ((DelegateTypeSymbol)query.Arguments[0].Type).Invoke,
            [new LirArgument(item)], location, Callable: match));
        current.Terminator = new LirBranch(Operand.From(matched), append.Id, advance.Id, location);
        current = append;
        // The private result has no source-level alias; append the original Copy snapshot.
        current.Instructions.Add(new LirListAdd(new(result, []), item, location));
        Goto(advance, location);
        current = advance;
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), location));
        Goto(test, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return Operand.From(result);
    }
}
