namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerSequenceForEach(HirSequenceForEach traversal)
    {
        var location = traversal.Location;
        var reservation = $"forEach{loan++}";
        Place source = null!;
        Operand action = default;
        foreach (var position in traversal.ArgumentEvaluationOrder)
            if (position == 0)
            {
                source = LowerBorrowPlace(traversal.Receiver);
                current.Instructions.Add(new LirBorrowStart(reservation, source, location));
                source = source with { ThroughLoan = reservation };
            }
            else action = LowerExpression(traversal.Action);
        var count = SequenceLength(source, location);
        var index = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirDefault(index, location));
        var test = NewBlock();
        var body = NewBlock();
        var after = NewBlock();
        Goto(test, location);
        current = test;
        var more = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(more, Operand.From(index), BinaryOperator.Less, count, location));
        current.Terminator = new LirBranch(Operand.From(more), body.Id, after.Id, location);
        current = body;
        var address = new ReferenceValue(reference++, ((SequenceTypeSymbol)source.Type).ElementType);
        current.Instructions.Add(new LirElementAddress(address, source, Operand.From(index), location, BoundsProven: true));
        var item = Load(source with { AddressReference = address, ReferenceDepth = source.Fields.Count, ElementDepth = source.Fields.Count }, location);
        current.Instructions.Add(new LirCall(null, ((DelegateTypeSymbol)traversal.Action.Type).Invoke,
            [new LirArgument(item)], location, Callable: action));
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), location));
        Goto(test, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);
    }
}
