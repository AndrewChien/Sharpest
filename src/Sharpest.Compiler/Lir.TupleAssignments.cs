namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerTupleAssignment(HirTupleAssignment tuple, bool discard = false)
    {
        var saved = new List<(Place? Place, HirExpression Expression, string? Loan)>();
        var hasProperties = tuple.Targets.Any(t => t is HirTuplePropertyTarget);
        scopes.Add([]);
        foreach (var expression in tuple.Targets)
        {
            if (expression is null) continue;
            if (expression is HirTuplePropertyTarget property)
            {
                Place? receiver = null;
                string? receiverLoan = null;
                if (property.Receiver is { } capture)
                {
                    receiver = LowerBorrowPlace(property.Target.Receiver!);
                    receiverLoan = $"deconstruct{loan++}";
                    current.Instructions.Add(new LirBorrowStart(receiverLoan, receiver, expression.Location, ParameterMode.Ref, TwoPhase: true));
                    references.Add(capture.Id, receiver);
                }
                foreach (var position in property.Target.IndexEvaluationOrder ?? Enumerable.Range(0, property.Indices.Count).ToArray())
                    Save(property.Indices[position]);
                saved.Add((receiver, expression, receiverLoan));
                continue;
            }
            var place = LowerPlace(expression);
            string? reservation = null;
            if (place.HasElementSource || place.Sources.Any(p => p.Fields.Count != 0 && !p.Root.Type.IsCopy))
            {
                reservation = $"deconstruct{loan++}";
                current.Instructions.Add(new LirBorrowStart(reservation, place, expression.Location, AddressOnly: !place.HasElementSource));
            }
            saved.Add((place, expression, reservation));
        }
        Save(tuple.Input);
        foreach (var value in tuple.Values) Save(value);
        // Reservations protect evaluation/conversion. Check all writes before releasing
        // them, so sequential setters on one receiver do not hold conflicting loans.
        for (var later = 0; later < saved.Count; later++)
        {
            if (saved[later].Place is not { } laterPlace) continue;
            for (var earlier = 0; earlier < later; earlier++)
            {
                if (saved[earlier].Place is not { } earlierPlace) continue;
                foreach (var write in earlierPlace.Sources)
                    foreach (var address in laterPlace.Sources)
                    {
                        if (write.Canonical.Root != address.Canonical.Root) continue;
                        var prefix = Prefix(write.Canonical.Fields, address.Canonical.Fields);
                        var overlap = prefix || Prefix(address.Canonical.Fields, write.Canonical.Fields);
                        if (laterPlace.HasElementSource)
                        {
                            var setter = saved[earlier].Expression is HirTuplePropertyTarget;
                            var elementWrite = write.HasElementSource || InlineElement(saved[earlier].Expression);
                            if (setter ? overlap && !(earlierPlace.Type.IsCopy && InlineElement(saved[earlier].Expression) && InlineElement(saved[later].Expression))
                                : !elementWrite && prefix || elementWrite && !earlierPlace.Type.IsCopy && overlap && !InlineElement(saved[later].Expression))
                                diagnostics.Report("OWN2002", "较早的解构写入可能释放或替换后续目标保存的元素地址来源。", tuple.Location);
                        }
                        else if (hasProperties && InvalidatesReceiver(write.Canonical, saved[earlier].Expression,
                            address.Canonical, saved[later].Expression))
                            diagnostics.Report("OWN2002", "较早的解构写入可能替换后续目标依赖的对象句柄。", tuple.Location);
                    }
            }
        }
        foreach (var target in saved.Where(t => t.Loan is not null && (hasProperties || t.Place!.HasElementSource)))
            current.Instructions.Add(new LirBorrowEnd(target.Loan!, tuple.Location));
        var index = 0;
        for (var i = 0; i < tuple.Targets.Count; i++)
        {
            if (tuple.Targets[i] is null) continue;
            var target = saved[index++];
            if (target.Expression is HirTuplePropertyTarget property)
            {
                LowerExpression(property.Setter);
                if (property.Receiver is { } receiver) references.Remove(receiver.Id);
                continue;
            }
            var place = target.Place!;
            if (!hasProperties && !place.HasElementSource && target.Loan is not null)
                current.Instructions.Add(new LirBorrowEnd(target.Loan, tuple.Location));
            var value = Operand.From(variables[tuple.Values[i].Variable.Id]);
            if (place.Fields.Count == 0 && place.ElementDepth is null && !place.Type.IsCopy &&
                place.ThroughLoan is null && place.AddressReference is null)
                Transfer(place.Root, value, tuple.Location);
            else current.Instructions.Add(new LirStore(place, value, tuple.Location));
        }
        var result = discard ? new Operand(TypeSymbol.Void, null, 0) : LowerExpression(tuple.Result);
        EndScope(tuple.Location);
        return result;

        void Save(HirDeclare declaration)
        {
            if (declaration.Variable.Type.IsBorrowedValue)
            {
                var view = LowerView(declaration.Initializer!);
                var storage = AddVariable(declaration.Variable);
                current.Instructions.Add(new LirStorageLive(storage, tuple.Location));
                current.Instructions.Add(new LirViewCopy(storage, Operand.From(view.Value), tuple.Location));
                views.Add(declaration.Variable.Id, BorrowView(storage, ViewPlace(view), storage.Type, tuple.Location));
                return;
            }
            var slot = AddVariable(declaration.Variable);
            current.Instructions.Add(new LirStorageLive(slot, tuple.Location));
            Transfer(slot, LowerExpression(declaration.Initializer!), tuple.Location);
        }
    }

    private static bool InvalidatesReceiver(Place write, HirExpression operation, Place address, HirExpression target)
    {
        var setter = operation is HirTuplePropertyTarget;
        if (!setter && operation.Type.IsCopy) return false;
        // A setter can replace descendants, but cannot relocate its own receiver.
        // A captured class receiver also depends on its own handle staying valid.
        var inclusive = target is HirTuplePropertyTarget;
        for (var depth = 0; depth < address.Fields.Count + (inclusive ? 1 : 0); depth++)
        {
            var type = depth == 0 ? address.Root.Type : address.Fields[depth - 1].Type;
            if (type is not NamedTypeSymbol { IsStruct: false } and not TypeParameterSymbol) continue;
            var dependency = address.Fields.Take(depth).ToArray();
            if (write.HasElementSource ? Prefix(write.Fields, dependency) || Prefix(dependency, write.Fields)
                : Prefix(write.Fields, dependency) && (!setter || write.Fields.Count < dependency.Length))
                return true;
        }
        return false;
    }

    private static bool Prefix(IReadOnlyList<FieldSymbol> first, IReadOnlyList<FieldSymbol> second) =>
        first.Count <= second.Count && first.SequenceEqual(second.Take(first.Count));

    private static bool InlineElement(HirExpression expression) => expression switch
    {
        HirTuplePropertyTarget { Target.Receiver: { Type: NamedTypeSymbol { IsStruct: true } } receiver } => InlineElement(receiver),
        HirField { Field.DeclaringType.IsStruct: true } field => InlineElement(field.Receiver),
        HirIndex index => PlainReceiver(index.Receiver),
        _ => false
    };

    private static bool PlainReceiver(HirExpression expression) => expression switch
    {
        HirVariable => true,
        HirField field => PlainReceiver(field.Receiver),
        _ => false
    };
}
