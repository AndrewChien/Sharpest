namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue CopyListToArray(HirListCopyTo copy, Frame frame)
    {
        var source = BorrowPlace(copy.Receiver, frame).Read().RequireInitialized().List!;
        var arrayPosition = copy.Arguments.Count == 4 ? 1 : 0;
        var arguments = new int[copy.Arguments.Count];
        RuntimeValue? target = null;
        foreach (var position in copy.ArgumentEvaluationOrder)
        {
            if (position == arrayPosition) target = BorrowPlace(copy.Arguments[position], frame).Read().RequireInitialized();
            else arguments[position] = (int)Evaluate(copy.Arguments[position], frame).Scalar;
        }
        var range = arguments.Length == 4;
        var index = range ? arguments[0] : 0;
        var count = range ? arguments[3] : source.Count;
        var arrayIndex = arguments.Length == 1 ? 0 : arguments[range ? 2 : 1];
        if ((uint)index > (uint)source.Count || (uint)count > (uint)(source.Count - index))
            throw new SharpestPanicException("List.CopyTo 来源范围越界。");
        var capacity = SequenceLength(target!);
        if ((uint)arrayIndex > (uint)capacity || (uint)count > (uint)(capacity - arrayIndex))
            throw new SharpestPanicException("List.CopyTo 目标范围越界。");
        for (var offset = 0; offset < count; offset++)
        {
            Step();
            target!.WithField(arrayIndex + offset, source.Buffer.Object!.Fields[index + offset]);
        }
        return new(TypeSymbol.Void);
    }
}
