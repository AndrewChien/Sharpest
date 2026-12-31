namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerTupleAssignment(HirTupleAssignment tuple, bool discard = false)
    {
        var saved = new List<(Place Place, HirExpression Expression, string? Loan)>();
        foreach (var expression in tuple.Targets)
        {
            if (expression is null) continue;
            var place = LowerPlace(expression);
            string? reservation = null;
            if (place.HasElementSource || place.Sources.Any(p => p.Fields.Count != 0 && !p.Root.Type.IsCopy))
            {
                reservation = $"deconstruct{loan++}";
                current.Instructions.Add(new LirBorrowStart(reservation, place, expression.Location, AddressOnly: !place.HasElementSource));
            }
            saved.Add((place, expression, reservation));
        }
        scopes.Add([]);
        Save(tuple.Input);
        foreach (var value in tuple.Values) Save(value);
        // Element reservations freeze the storage through all evaluation/conversion.
        // Before stores, independently reject writes that could invalidate a later saved address.
        for (var later = 0; later < saved.Count; later++)
        {
            if (!saved[later].Place.HasElementSource) continue;
            for (var earlier = 0; earlier < later; earlier++)
                foreach (var write in saved[earlier].Place.Sources)
                    foreach (var address in saved[later].Place.Sources)
                    {
                        if (write.Canonical.Root != address.Canonical.Root) continue;
                        var prefix = Prefix(write.Canonical.Fields, address.Canonical.Fields);
                        var overlap = prefix || Prefix(address.Canonical.Fields, write.Canonical.Fields);
                        var elementWrite = write.HasElementSource || InlineElement(saved[earlier].Expression);
                        if (!elementWrite && prefix || elementWrite && !saved[earlier].Place.Type.IsCopy && overlap && !InlineElement(saved[later].Expression))
                            diagnostics.Report("OWN2002", "较早的解构写入可能释放或替换后续目标保存的元素地址来源。", tuple.Location);
                    }
        }
        foreach (var target in saved.Where(t => t.Place.HasElementSource && t.Loan is not null))
            current.Instructions.Add(new LirBorrowEnd(target.Loan!, tuple.Location));
        var index = 0;
        for (var i = 0; i < tuple.Targets.Count; i++)
        {
            if (tuple.Targets[i] is null) continue;
            var target = saved[index++];
            if (!target.Place.HasElementSource && target.Loan is not null)
                current.Instructions.Add(new LirBorrowEnd(target.Loan, tuple.Location));
            var value = Operand.From(variables[tuple.Values[i].Variable.Id]);
            if (target.Place.Fields.Count == 0 && target.Place.ElementDepth is null && !target.Place.Type.IsCopy &&
                target.Place.ThroughLoan is null && target.Place.AddressReference is null)
                Transfer(target.Place.Root, value, tuple.Location);
            else current.Instructions.Add(new LirStore(target.Place, value, tuple.Location));
        }
        var result = discard ? new Operand(TypeSymbol.Void, null, 0) : LowerExpression(tuple.Result);
        EndScope(tuple.Location);
        return result;

        void Save(HirDeclare declaration)
        {
            var slot = AddVariable(declaration.Variable);
            current.Instructions.Add(new LirStorageLive(slot, tuple.Location));
            Transfer(slot, LowerExpression(declaration.Initializer!), tuple.Location);
        }
    }

    private static bool Prefix(IReadOnlyList<FieldSymbol> first, IReadOnlyList<FieldSymbol> second) =>
        first.Count <= second.Count && first.SequenceEqual(second.Take(first.Count));

    private static bool InlineElement(HirExpression expression) => expression switch
    {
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
