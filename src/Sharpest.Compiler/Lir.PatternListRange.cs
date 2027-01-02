namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerPatternListRange(HirPatternListRange range)
    {
        var location = range.Location;
        var target = LowerBorrowPlace(range.Receiver);
        var reservation = $"patternRange{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, location, ParameterMode.Ref, TwoPhase:true));
        var index = range.Index is not null && !range.SourceFirst ? LowerExpression(range.Index) : (Operand?)null;
        string? sourceLoan = null;
        if (range.Source.Type.IsBorrowedValue) views.Add(range.Input.Id, LowerView(range.Source));
        else
        {
            var input = LowerBorrowPlace(range.Source);
            references.Add(range.Input.Id, input);
            if (range.Index is not null && range.SourceFirst)
            {
                sourceLoan = $"patternInput{loan++}";
                current.Instructions.Add(new LirBorrowStart(sourceLoan, input, location));
            }
        }
        if (range.Index is not null && range.SourceFirst) index = LowerExpression(range.Index);
        if (sourceLoan is not null) current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        current.Instructions.Add(new LirBorrowActivate(reservation, location));
        target = target with { ThroughLoan = reservation };
        references.Add(range.Target.Id, target);
        Operand? oldCount = null;
        if (index is { } at)
        {
            oldCount = SequenceLength(target, location);
            // Validate even an empty insertion, after all arguments and before
            // GetEnumerator. The internal zero-length view never escapes.
            var check = Temporary(new SpanTypeSymbol(((ListTypeSymbol)target.Type).ElementType, false), location);
            current.Instructions.Add(new LirNewView(check, target, at, Operand.Int(0), location));
        }
        // Inner declarations and loop conditions end expressions. Keep the
        // receiver, source and enclosing owners alive across those boundaries.
        var enclosingOwners = expressionOwners.ToArray();
        expressionOwners.Clear();
        LowerStatement(range.Body);
        if (index is { } start)
        {
            var count = SequenceLength(target, location);
            var added = Temporary(TypeSymbol.Bool, location);
            var suffix = Temporary(TypeSymbol.Bool, location);
            var needed = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(added, count, BinaryOperator.NotEqual, oldCount!.Value, location));
            current.Instructions.Add(new LirBinary(suffix, start, BinaryOperator.NotEqual, oldCount.Value, location));
            current.Instructions.Add(new LirBinary(needed, Operand.From(added), BinaryOperator.BitAnd, Operand.From(suffix), location));
            var rotate = NewBlock();
            var done = NewBlock();
            current.Terminator = new LirBranch(Operand.From(needed), rotate.Id, done.Id, location);
            current = rotate;
            // A S B -> A reverse(S) reverse(B) -> A B S. Each complete value
            // moves a bounded number of times, without cloning or dropping it.
            Reverse(start, Subtract(oldCount.Value, start, location));
            Reverse(oldCount.Value, Subtract(count, oldCount.Value, location));
            Reverse(start, Subtract(count, start, location));
            current.Terminator = new LirGoto(done.Id, location);
            current = done;
        }
        expressionOwners.InsertRange(0, enclosingOwners);
        references.Remove(range.Target.Id);
        if (range.Source.Type.IsBorrowedValue) views.Remove(range.Input.Id);
        else references.Remove(range.Input.Id);
        current.Instructions.Add(new LirBorrowEnd(reservation, location));
        return new(TypeSymbol.Void, null, 0);

        void Reverse(Operand start, Operand length)
        {
            var view = Temporary(new SpanTypeSymbol(((ListTypeSymbol)target.Type).ElementType, false), location);
            current.Instructions.Add(new LirNewView(view, target, start, length, location));
            current.Instructions.Add(new LirSpanReverse(new(view, [], reservation, Provenance: target.Canonical), location));
        }
    }
}
