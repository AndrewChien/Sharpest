namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListRemoveAll(HirListRemoveAll remove)
    {
        var location = remove.Location;
        var target = LowerBorrowPlace(remove.Receiver);
        var reservation = $"removeAll{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase: true));
        var match = LowerExpression(remove.Match);
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        target = target with { ThroughLoan = reservation };
        var count = SequenceLength(target, location);
        var read = Temporary(TypeSymbol.Int, location);
        var kept = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirDefault(read, location));
        current.Instructions.Add(new LirDefault(kept, location));

        var test = NewBlock();
        var body = NewBlock();
        var keep = NewBlock();
        var move = NewBlock();
        var keptItem = NewBlock();
        var advance = NewBlock();
        var after = NewBlock();
        Goto(test, location);
        current = test;
        var more = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(more, Operand.From(read), BinaryOperator.Less, count, location));
        current.Terminator = new LirBranch(Operand.From(more), body.Id, after.Id, location);

        current = body;
        var element = ((ListTypeSymbol)target.Type).ElementType;
        var readAddress = new ReferenceValue(reference++, element);
        current.Instructions.Add(new LirElementAddress(readAddress, target, Operand.From(read), location, BoundsProven: true));
        var item = Load(target with { AddressReference = readAddress, ReferenceDepth = target.Fields.Count, ElementDepth = target.Fields.Count }, location);
        var matched = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirCall(matched, ((DelegateTypeSymbol)remove.Match.Type).Invoke, [new LirArgument(item)], location, Callable: match));
        current.Terminator = new LirBranch(Operand.From(matched), advance.Id, keep.Id, location);

        current = keep;
        var displaced = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(displaced, Operand.From(kept), BinaryOperator.NotEqual, Operand.From(read), location));
        current.Terminator = new LirBranch(Operand.From(displaced), move.Id, keptItem.Id, location);
        current = move;
        // kept <= read < the original Count, and earlier writes cannot reach an unread item.
        var writeAddress = new ReferenceValue(reference++, element);
        current.Instructions.Add(new LirElementAddress(writeAddress, target, Operand.From(kept), location, BoundsProven: true));
        current.Instructions.Add(new LirStore(target with { AddressReference = writeAddress, ReferenceDepth = target.Fields.Count, ElementDepth = target.Fields.Count }, item, location));
        Goto(keptItem, location);
        current = keptItem;
        current.Instructions.Add(new LirBinary(kept, Operand.From(kept), BinaryOperator.Add, Operand.Int(1), location));
        Goto(advance, location);
        current = advance;
        current.Instructions.Add(new LirBinary(read, Operand.From(read), BinaryOperator.Add, Operand.Int(1), location));
        Goto(test, location);

        current = after;
        var removed = Subtract(count, Operand.From(kept), location);
        current.Instructions.Add(new LirListRemoveRange(target, Operand.From(kept), removed, location));
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return removed;
    }
}
