namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerBinarySearch(HirBinarySearch search)
    {
        var location = search.Location;
        Place source;
        Operand value = default;
        Operand? comparer = null;
        Operand index = Operand.Int(0), count = default;
        string? sourceLoan = null;
        if (search.Receiver.Type is ArrayTypeSymbol array)
        {
            Place? target = null;
            sourceLoan = $"arraySearch{loan++}";
            foreach (var position in search.ArgumentEvaluationOrder!)
                switch (position)
                {
                    case -1:
                        target = LowerBorrowPlace(search.Receiver);
                        current.Instructions.Add(new LirBorrowStart(sourceLoan, target, location));
                        break;
                    case 0: index = LowerExpression(search.Index!); break;
                    case 1: count = LowerExpression(search.Count!); break;
                    case 2: value = LowerExpression(search.Value); break;
                }
            var view = Temporary(new SpanTypeSymbol(array.ElementType, true), location);
            current.Instructions.Add(new LirNewView(view, target! with { ThroughLoan = sourceLoan }, index,
                search.Count is null ? null : count, location));
            source = new(view, [], sourceLoan, Provenance: target!.Canonical);
        }
        else
        {
            source = LowerBorrowPlace(search.Receiver);
            if (search.Index is not null)
            {
                foreach (var position in search.ArgumentEvaluationOrder!)
                    switch (position)
                    {
                        case 0: index = LowerExpression(search.Index); break;
                        case 1: count = LowerExpression(search.Count!); break;
                        case 2: value = LowerExpression(search.Value); break;
                        case 3 when search.Comparer is not null: comparer = LowerExpression(search.Comparer); break;
                    }
                var view = Temporary(source.Type, location);
                current.Instructions.Add(new LirNewView(view, source, index, count, location));
                source = new(view, [], source.ThroughLoan, Provenance: source.Canonical);
            }
            else
            {
                if (search.ComparerFirst) comparer = LowerExpression(search.Comparer!);
                value = LowerExpression(search.Value);
                if (search.Comparer is not null && !search.ComparerFirst) comparer = LowerExpression(search.Comparer);
            }
        }
        var result = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirBinarySearch(result, source, value, location, comparer, search.Compare, search.Comparable, search.NeedleReceiver));
        if (sourceLoan is not null) current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        if (search.Index is null) return Operand.From(result);
        var found = Temporary(TypeSymbol.Bool, location);
        current.Instructions.Add(new LirBinary(found, Operand.From(result), BinaryOperator.GreaterOrEqual, Operand.Int(0), location));
        var hit = NewBlock();
        var miss = NewBlock();
        var after = NewBlock();
        current.Terminator = new LirBranch(Operand.From(found), hit.Id, miss.Id, location);
        current = hit;
        current.Instructions.Add(new LirBinary(result, Operand.From(result), BinaryOperator.Add, index, location));
        Goto(after, location);
        current = miss;
        // ~(relative insertion point) - index == ~(absolute insertion point).
        current.Instructions.Add(new LirBinary(result, Operand.From(result), BinaryOperator.Subtract, index, location));
        Goto(after, location);
        current = after;
        return Operand.From(result);
    }
}
