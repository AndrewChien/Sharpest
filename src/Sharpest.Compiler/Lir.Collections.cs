namespace Sharpest.Compiler;

// Only for a fresh collection whose checked final extent covers this copy.
// Source and target have the same Copy element type and cannot overlap.
public sealed record LirCollectionCopy(Place Target, Operand Offset, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Offset];
}

// Publish the initialized prefix only after all fresh List elements are written.
public sealed record LirListInitializeCount(Place List, Operand Count, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Count];
}

internal sealed partial class Lowering
{
    private Slot LowerCollectionBuffer(HirCollection collection)
    {
        var location = collection.Location;
        var elements = new List<(Operand? Item, ViewValue? Spread, Operand Length, SourceLocation Location)>();
        var count = Operand.Int(collection.Elements.Count(element => !element.Spread));
        // Save values and read-only spread handles in source order. The later reads
        // keep each source borrowed while the remaining expressions are evaluated.
        foreach (var element in collection.Elements)
        {
            if (!element.Spread)
            {
                elements.Add((LowerExpression(element.Value), null, Operand.Int(1), element.Value.Location));
                continue;
            }
            var view = LowerView(element.Value);
            var length = SequenceLength(ViewPlace(view), element.Value.Location);
            var total = Temporary(TypeSymbol.Int, element.Value.Location);
            current.Instructions.Add(new LirBinary(total, count, BinaryOperator.Add, length, element.Value.Location));
            // Both addends are nonnegative i32 lengths. Overflow past int.MaxValue
            // is necessarily negative; check every addition before adding again.
            current.Instructions.Add(new LirRangeEndpoint(Operand.From(total), element.Value.Location));
            count = Operand.From(total);
            elements.Add((null, view, length, element.Value.Location));
        }
        Slot result;
        if (collection.CollectionType is SpanTypeSymbol)
        {
            result = new(slots.Count, $"$collection{slots.Count}", new ArrayTypeSymbol(collection.CollectionType.ElementType), location, IsStackBuffer: true);
            slots.Add(result);
            scopes[0].Add(result);
            current.Instructions.Add(new LirStackAlloc(result, count, location, InitializationOverwritten: true));
        }
        else
        {
            result = Temporary(collection.Type, location);
            current.Instructions.Add(collection.Type is ListTypeSymbol
                ? new LirNewList(result, count, location)
                : new LirNewArray(result, count, location, InitializationOverwritten: true));
        }
        var offset = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirDefault(offset, location));
        foreach (var element in elements)
        {
            if (element.Item is { } item)
            {
                Append(item, element.Location);
                continue;
            }
            var view = element.Spread!;
            var sourceType = ((SpanTypeSymbol)view.Value.Type).ElementType;
            if (sourceType == collection.CollectionType.ElementType)
            {
                current.Instructions.Add(new LirCollectionCopy(new(result, []), Operand.From(offset), ViewPlace(view), element.Location));
                current.Instructions.Add(new LirBinary(offset, Operand.From(offset), BinaryOperator.Add, element.Length, element.Location));
                continue;
            }
            var index = Temporary(TypeSymbol.Int, element.Location);
            current.Instructions.Add(new LirDefault(index, element.Location));
            var test = NewBlock();
            var body = NewBlock();
            var after = NewBlock();
            Goto(test, element.Location);
            current = test;
            var more = Temporary(TypeSymbol.Bool, element.Location);
            current.Instructions.Add(new LirBinary(more, Operand.From(index), BinaryOperator.Less, element.Length, element.Location));
            current.Terminator = new LirBranch(Operand.From(more), body.Id, after.Id, element.Location);
            current = body;
            var source = ViewPlace(view);
            var address = new ReferenceValue(reference++, sourceType);
            current.Instructions.Add(new LirElementAddress(address, source, Operand.From(index), element.Location, BoundsProven: true));
            var value = Load(source with { AddressReference = address, ReferenceDepth = 0, ElementDepth = 0 }, element.Location);
            if (sourceType != collection.CollectionType.ElementType)
            {
                var widened = Temporary(TypeSymbol.Int, element.Location);
                current.Instructions.Add(new LirUnary(widened, sourceType == TypeSymbol.Byte ? UnaryOperator.WidenByte : UnaryOperator.WidenChar, value, element.Location));
                value = Operand.From(widened);
            }
            Append(value, element.Location);
            current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), element.Location));
            Goto(test, element.Location);
            current = after;
        }
        if (collection.Type is ListTypeSymbol)
            current.Instructions.Add(new LirListInitializeCount(new(result, []), count, location));
        return result;

        void Append(Operand value, SourceLocation site)
        {
            var target = new Place(result, []);
            var address = new ReferenceValue(reference++, collection.CollectionType.ElementType);
            current.Instructions.Add(new LirElementAddress(address, target, Operand.From(offset), site, BoundsProven: true));
            current.Instructions.Add(new LirStore(target with { AddressReference = address, ElementDepth = 0 }, value, site, IsInitialization: true));
            current.Instructions.Add(new LirBinary(offset, Operand.From(offset), BinaryOperator.Add, Operand.Int(1), site));
        }
    }
}
