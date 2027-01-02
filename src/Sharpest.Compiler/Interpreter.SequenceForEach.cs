namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ForEachSequence(HirSequenceForEach traversal, Frame frame)
    {
        RuntimeValue source = null!, action = null!;
        foreach (var position in traversal.ArgumentEvaluationOrder)
            if (position == 0) source = BorrowPlace(traversal.Receiver, frame).Read().RequireInitialized();
            else action = Evaluate(traversal.Action, frame);
        var count = SequenceLength(source);
        for (var index = 0; index < count; index++)
            Call(action.Callable!, [new RuntimeArgument(source.ReadField(index))]);
        return new(TypeSymbol.Void);
    }
}
