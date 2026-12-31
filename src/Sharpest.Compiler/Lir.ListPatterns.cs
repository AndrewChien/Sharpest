namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerListPatternSlice(HirListSlice copy)
    {
        var location = copy.Location;
        var source = LowerBorrowPlace(copy.Receiver);
        var id = $"listSlice{loan++}";
        current.Instructions.Add(new LirBorrowStart(id, source, location));
        source = source with { ThroughLoan = id };
        var count = SequenceLength(source, location);
        var result = Temporary(copy.Type, location);
        current.Instructions.Add(new LirNewList(result, count, location));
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
        var address = new ReferenceValue(reference++, copy.ListType.ElementType);
        current.Instructions.Add(new LirElementAddress(address, source, Operand.From(index), location, BoundsProven: true));
        var value = Load(source with { AddressReference = address, ReferenceDepth = source.Fields.Count, ElementDepth = source.Fields.Count }, location);
        current.Instructions.Add(new LirListAdd(new(result, []), value, location));
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), location));
        Goto(test, location);
        current = after;
        current.Instructions.Add(new LirBorrowEnd(id, location));
        return Operand.From(result);
    }
}
