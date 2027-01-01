namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue SearchListIndex(HirListIndexSearch search, Frame frame)
    {
        var list = BorrowPlace(search.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new RuntimeValue[search.Arguments.Count];
        foreach (var position in search.ArgumentEvaluationOrder) arguments[position] = Evaluate(search.Arguments[position], frame);
        var start = arguments.Length > 1 ? arguments[1].Scalar : search.Reverse ? list.Count - 1 : 0;
        if (search.Reverse)
        {
            if (arguments.Length == 2 && start >= list.Count) throw new SharpestPanicException("List 搜索范围越界。");
            if (list.Count == 0) return new(TypeSymbol.Int, -1);
        }
        if (search.Reverse ? (uint)start >= (uint)list.Count : (uint)start > (uint)list.Count)
            throw new SharpestPanicException("List 搜索范围越界。");
        var available = search.Reverse ? start + 1 : list.Count - start;
        var count = arguments.Length == 3 ? arguments[2].Scalar : available;
        if ((uint)count > (uint)available) throw new SharpestPanicException("List 搜索范围越界。");
        var element = ((ListTypeSymbol)search.Receiver.Type).ElementType;
        for (var offset = 0; offset < count; offset++)
        {
            var index = search.Reverse ? (int)start - offset : (int)start + offset;
            if (SequenceValuesEqual(list.Buffer.Object!.Fields[index], arguments[0], element, search.Equality)) return new(TypeSymbol.Int, index);
        }
        return new(TypeSymbol.Int, -1);
    }
}
