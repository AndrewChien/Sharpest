namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerNullableDefault(HirNullableDefault operation)
    {
        var location = operation.Location;
        var result = Temporary(operation.Type, location);
        scopes.Add([]);
        var source = LowerBorrowPlace(operation.Receiver);
        // Receiver initialization is checked before arguments; its value is read after them.
        var observation = $"nullable{loan++}";
        current.Instructions.Add(new LirBorrowStart(observation, source, location));
        current.Instructions.Add(new LirBorrowEnd(observation, location));
        string? reservation = null;
        if (source.Sources.Any(place => place.HasElementSource || place.Fields.Count != 0 && !place.Root.Type.IsCopy))
        {
            reservation = $"nullable{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, source, location, AddressOnly: !source.HasElementSource));
        }
        var fallback = CopyToTemporary(LowerExpression(operation.Fallback), location);
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        var receiver = Load(source, location);
        var active = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirVariantTest(active, new Place(receiver.Slot!, []), 1, location));
        var present = NewBlock();
        var missing = NewBlock();
        var join = NewBlock();
        current.Terminator = new LirBranch(Operand.From(active), present.Id, missing.Id, location);
        current = present;
        current.Instructions.Add(new LirVariantUnwrap(result, receiver, 1, location));
        Goto(join, location);
        current = missing;
        Transfer(result, fallback, location);
        Goto(join, location);
        current = join;
        EndScope(location);
        return Operand.From(result);
    }

    private Operand LowerNullableUpdate(HirNullableUpdate update)
    {
        var location = update.Location;
        var target = LowerPlace(update.Target);
        string? reservation = null;
        if (target.Sources.Any(p => p.HasElementSource || p.Fields.Count != 0 && !p.Root.Type.IsCopy))
        {
            reservation = $"assign{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, target, location, AddressOnly: !target.HasElementSource));
        }
        scopes.Add([]);
        var previous = AddVariable(update.Previous);
        current.Instructions.Add(new LirStorageLive(previous, location));
        Transfer(previous, Load(target, location), location);
        var value = LowerExpression(update.Value);
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        current.Instructions.Add(new LirStore(target, value, location));
        var result = CopyToTemporary(update.IsPostfix ? Operand.From(previous) : value, location);
        EndScope(location);
        return result;
    }

    private Operand LowerLiftedOperation(HirLiftedOperation operation)
    {
        return LowerSnapshots(operation.Snapshots, operation.Result, operation.Location);
    }

    private Operand LowerConditionalAccess(HirConditionalAccess access)
    {
        var location = access.Location;
        var source = LowerBorrowPlace(access.Input);
        var nullable = access.Input.Type is VariantTypeSymbol { IsNullable: true };
        var result = access.Type == TypeSymbol.Void ? null : Temporary(access.Type, location);
        var present = NewBlock();
        var join = NewBlock();
        if (nullable)
        {
            var missing = NewBlock();
            var test = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirVariantTest(test, source, 1, location));
            current.Terminator = new LirBranch(Operand.From(test), present.Id, missing.Id, location);
            current = missing;
            if (result is not null) current.Instructions.Add(new LirVariant(result, 0, null, location));
            Goto(join, location);
        }
        else Goto(present, location);
        current = present;
        scopes.Add([]);
        if (access.Receiver.Type.IsCopy)
        {
            var snapshot = AddVariable(access.Receiver);
            current.Instructions.Add(new LirStorageLive(snapshot, location));
            if (nullable) current.Instructions.Add(new LirVariantPeek(snapshot, source, 1, location));
            else current.Instructions.Add(new LirLoad(snapshot, source, location));
        }
        else
        {
            var address = new ReferenceValue(reference++, access.Receiver.Type);
            current.Instructions.Add(nullable ? new LirVariantAddress(address, source, 1, location)
                : new LirPlaceAddress(address, source, location));
            // The payload remains owned by its source. Treat its projection as
            // an interior location: writes are allowed, moving an owner is not.
            references.Add(access.Receiver.Id, source with { AddressReference = address, ReferenceDepth = source.Fields.Count,
                ElementDepth = source.Fields.Count, Provenance = source });
        }
        var value = LowerExpression(access.Access);
        if (result is not null)
        {
            if (access.Access.Type == access.Type) Transfer(result, value, location);
            else current.Instructions.Add(new LirVariant(result, 1, value, location));
        }
        references.Remove(access.Receiver.Id);
        EndScope(location);
        Goto(join, location);
        current = join;
        return result is null ? new(TypeSymbol.Void, null, 0) : Operand.From(result);
    }

    private Place LowerCoalesceAssignment(HirCoalesceAssign assignment)
    {
        var location = assignment.Location;
        var target = LowerPlace(assignment.Target);
        var present = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirVariantTest(present, target, 1, location));
        var missing = NewBlock();
        var join = NewBlock();
        current.Terminator = new LirBranch(Operand.From(present), join.Id, missing.Id, location);
        current = missing;
        string? reservation = null;
        if (target.Sources.Any(p => p.HasElementSource || p.Fields.Count != 0 && !p.Root.Type.IsCopy))
        {
            reservation = $"assign{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, target, location, AddressOnly: !target.HasElementSource));
        }
        var value = LowerExpression(assignment.Value);
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, location));
        if (target.Fields.Count == 0 && target.ElementDepth is null && !target.Type.IsCopy && target.ThroughLoan is null && target.AddressReference is null)
            Transfer(target.Root, value, location);
        else current.Instructions.Add(new LirStore(target, value, location));
        Goto(join, location);
        current = join;
        return target;
    }

    private Place LowerCoalesceResultPlace(HirCoalesceAssign assignment)
    {
        var source = LowerCoalesceAssignment(assignment);
        if (assignment.Type == assignment.Target.Type)
            return assignment.Target is HirField { IsPropertySetTarget: true }
                ? BorrowPropertyValue(source, assignment.Location) : source;
        // A payload observation carries the whole nullable's provenance and a
        // shared loan. It cannot become a second owner or outlive replacement.
        var id = $"coalesce{loan++}";
        current.Instructions.Add(new LirBorrowStart(id, source, assignment.Location));
        source = source with { ThroughLoan = id };
        var snapshot = new Slot(slots.Count, $"$peek{slots.Count}", assignment.Type, assignment.Location, Mode: ParameterMode.In);
        slots.Add(snapshot);
        current.Instructions.Add(new LirVariantPeek(snapshot, source, 1, assignment.Location));
        return new(snapshot, [], ThroughLoan: id, Provenance: source);
    }
}
