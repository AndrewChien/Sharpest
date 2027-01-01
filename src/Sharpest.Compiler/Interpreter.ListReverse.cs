namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ReverseList(HirListReverse reverse, Frame frame)
    {
        var list = BorrowPlace(reverse.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new int[reverse.Arguments.Count];
        foreach (var position in reverse.ArgumentEvaluationOrder) arguments[position] = (int)Evaluate(reverse.Arguments[position], frame).Scalar;
        var index = arguments.Length == 0 ? 0 : arguments[0];
        var count = arguments.Length == 0 ? list.Count : arguments[1];
        if ((uint)index > (uint)list.Count || (uint)count > (uint)(list.Count - index))
            throw new SharpestPanicException("List.Reverse 范围越界。");
        for (var offset = 0; offset < count / 2; offset++)
        {
            Step();
            var first = index + offset;
            var last = index + count - 1 - offset;
            var fields = list.Buffer.Object!.Fields;
            (fields[first], fields[last]) = (fields[last], fields[first]);
        }
        return new(TypeSymbol.Void);
    }
}
