namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue CopyArray(HirArrayCopy copy, Frame frame)
    {
        var targetPosition = copy.Arguments.Count == 3 ? 1 : 2;
        RuntimeValue source = null!, target = null!;
        var arguments = new int[copy.Arguments.Count];
        foreach (var position in copy.ArgumentEvaluationOrder)
            if (position == 0) source = BorrowPlace(copy.Arguments[position], frame).Read().RequireInitialized();
            else if (position == targetPosition) target = BorrowPlace(copy.Arguments[position], frame).Read().RequireInitialized();
            else arguments[position] = (int)Evaluate(copy.Arguments[position], frame).Scalar;
        var sourceIndex = arguments.Length == 3 ? 0 : arguments[1];
        var targetIndex = arguments.Length == 3 ? 0 : arguments[3];
        var length = arguments[^1];
        if ((uint)sourceIndex > (uint)SequenceLength(source) || (uint)length > (uint)(SequenceLength(source) - sourceIndex))
            throw new SharpestPanicException("Array.Copy 来源范围越界。");
        if ((uint)targetIndex > (uint)SequenceLength(target) || (uint)length > (uint)(SequenceLength(target) - targetIndex))
            throw new SharpestPanicException("Array.Copy 目标范围越界。");
        for (var index = 0; index < length; index++)
        {
            Step();
            var offset = targetIndex > sourceIndex ? length - index - 1 : index;
            target.WithField(targetIndex + offset, source.ReadField(sourceIndex + offset));
        }
        return new(TypeSymbol.Void);
    }
}
