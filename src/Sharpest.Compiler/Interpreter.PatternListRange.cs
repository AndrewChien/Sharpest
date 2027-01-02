namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluatePatternListRange(HirPatternListRange range, Frame frame)
    {
        var target = BorrowPlace(range.Receiver, frame);
        var index = range.Index is not null && !range.SourceFirst ? (int)Evaluate(range.Index, frame).Scalar : (int?)null;
        var source = BorrowPlace(range.Source, frame);
        if (range.Index is not null && range.SourceFirst) index = (int)Evaluate(range.Index, frame).Scalar;
        var list = index is not null ? target.Read().RequireInitialized().List : null;
        var oldCount = list?.Count ?? 0;
        if (index is { } at && (uint)at > (uint)oldCount)
            throw new SharpestPanicException("List.InsertRange 下标越界。");
        frame.Scopes.Add([]);
        try
        {
            Bind(range.Target, target);
            Bind(range.Input, source);
            Execute(range.Body, frame);
            if (index is { } start && list!.Count != oldCount && start != oldCount)
            {
                // Keep the reference implementation independent of native
                // reversal: snapshot only in the host, then shift the suffix.
                var added = list.Count - oldCount;
                var fields = list.Buffer.Object!.Fields;
                var values = new RuntimeValue[added];
                for (var i = 0; i < added; i++) { Step(); values[i] = fields[oldCount + i]; }
                for (var i = oldCount - 1; i >= start; i--) { Step(); fields[i + added] = fields[i]; }
                for (var i = 0; i < added; i++) { Step(); fields[start + i] = values[i]; }
            }
            return new(TypeSymbol.Void);
        }
        finally { EndScope(frame); }

        void Bind(VariableSymbol variable, RuntimePlace place)
        {
            frame.Places.Add(variable.Id, place);
            frame.Borrowed.Add(variable.Id);
            frame.ReferenceLocals.Add(variable.Id);
            frame.Scopes[^1].Add(variable.Id);
        }
    }
}
