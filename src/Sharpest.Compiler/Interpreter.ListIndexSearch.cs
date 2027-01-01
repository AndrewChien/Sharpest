namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue SearchListIndex(HirListIndexSearch search, Frame frame)
    {
        var array = search.Receiver.Type is ArrayTypeSymbol;
        RuntimeValue? target = array ? null : BorrowPlace(search.Receiver, frame).Read().RequireInitialized();
        var arguments = new RuntimeValue[search.Arguments.Count];
        foreach (var position in search.ArgumentEvaluationOrder)
            if (position == -1) target = BorrowPlace(search.Receiver, frame).Read().RequireInitialized();
            else arguments[position] = Evaluate(search.Arguments[position], frame);
        var length = array ? SequenceLength(target!) : target!.List!.Count;
        var storage = array ? target! : target!.List!.Buffer;
        var rangeMessage = array ? "Array 搜索范围越界。" : "List 搜索范围越界。";
        var start = arguments.Length > 1 ? arguments[1].Scalar : search.Reverse ? length - 1 : 0;
        if (search.Reverse)
        {
            if (!array && arguments.Length == 2 && start >= length) throw new SharpestPanicException(rangeMessage);
            if (length == 0)
            {
                if (array && (start is < -1 or > 0 || arguments.Length == 3 && arguments[2].Scalar != 0))
                    throw new SharpestPanicException(rangeMessage);
                return new(TypeSymbol.Int, -1);
            }
        }
        if (search.Reverse ? (uint)start >= (uint)length : (uint)start > (uint)length)
            throw new SharpestPanicException(rangeMessage);
        var available = search.Reverse ? start + 1 : length - start;
        var count = arguments.Length == 3 ? arguments[2].Scalar : available;
        if ((uint)count > (uint)available) throw new SharpestPanicException(rangeMessage);
        var element = ((SequenceTypeSymbol)search.Receiver.Type).ElementType;
        for (var offset = 0; offset < count; offset++)
        {
            var index = search.Reverse ? (int)start - offset : (int)start + offset;
            if (SequenceValuesEqual(storage.ReadField(index), arguments[0], element, search.Equality)) return new(TypeSymbol.Int, index);
        }
        return new(TypeSymbol.Int, -1);
    }
}
