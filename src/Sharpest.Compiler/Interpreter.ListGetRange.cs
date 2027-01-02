namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue GetRangeFromList(HirListGetRange copy, Frame frame)
    {
        var source = BorrowPlace(copy.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new int[2];
        foreach (var position in copy.ArgumentEvaluationOrder)
            arguments[position] = (int)Evaluate(copy.Arguments[position], frame).Scalar;
        var index = arguments[0];
        var count = arguments[1];
        if ((uint)index > (uint)source.Count || (uint)count > (uint)(source.Count - index))
            throw new SharpestPanicException("List.GetRange 范围越界。");
        var type = (ListTypeSymbol)copy.Type;
        var result = new RuntimeList(AllocateListBuffer(type, count));
        for (var offset = 0; offset < count; offset++)
        {
            Step();
            AddToList(type, result, source.Buffer.Object!.Fields[index + offset]);
        }
        return new(copy.Type, List: result);
    }
}
