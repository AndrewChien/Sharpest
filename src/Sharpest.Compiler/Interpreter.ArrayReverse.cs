namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ReverseArray(HirArrayReverse reverse, Frame frame)
    {
        RuntimeValue? array = null;
        var arguments = new int[reverse.Arguments.Count];
        foreach (var position in reverse.ArgumentEvaluationOrder)
        {
            if (position == 0) array = BorrowPlace(reverse.Arguments[0], frame).Read().RequireInitialized();
            else arguments[position] = (int)Evaluate(reverse.Arguments[position], frame).Scalar;
        }
        var size = SequenceLength(array!);
        var index = arguments.Length == 1 ? 0 : arguments[1];
        var length = arguments.Length == 1 ? size : arguments[2];
        if ((uint)index > (uint)size || (uint)length > (uint)(size - index))
            throw new SharpestPanicException("Array.Reverse 范围越界。");
        for (var offset = 0; offset < length / 2; offset++)
        {
            Step();
            var first = index + offset;
            var last = index + length - 1 - offset;
            var saved = array!.ReadField(first);
            array.WithField(first, array.ReadField(last));
            array.WithField(last, saved);
        }
        return new(TypeSymbol.Void);
    }
}
