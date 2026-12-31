namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateTupleComparison(HirTupleComparison comparison, Frame frame)
        => EvaluateSnapshots(comparison.Snapshots, comparison.Result, frame);

    private RuntimeValue EvaluateSnapshots(IReadOnlyList<HirDeclare> snapshots, HirExpression expression, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            foreach (var snapshot in snapshots)
            {
                if (snapshot.Initializer is HirBorrowArgument borrowed)
                {
                    frame.Places[snapshot.Variable.Id] = BorrowPlace(borrowed.Value, frame);
                    frame.Borrowed.Add(snapshot.Variable.Id);
                }
                else frame[snapshot.Variable.Id] = Evaluate(snapshot.Initializer!, frame);
                frame.Scopes[^1].Add(snapshot.Variable.Id);
            }
            return Evaluate(expression, frame);
        }
        finally { EndScope(frame); }
    }

    private RuntimePlace VariantPeekPlace(HirVariantPeek peek, Frame frame)
    {
        var source = BorrowPlace(peek.Receiver, frame);
        if (source.Read().RequireInitialized().Variant!.Tag != peek.Tag)
            throw new SharpestPanicException("失败值分支与借用负载不匹配。");
        return source.Field(-1);
    }
}
