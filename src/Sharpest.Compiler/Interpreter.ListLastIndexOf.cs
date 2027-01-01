namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue LastIndexOfList(HirListLastIndexOf search, Frame frame)
    {
        var list = BorrowPlace(search.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new RuntimeValue[search.Arguments.Count];
        foreach (var position in search.ArgumentEvaluationOrder) arguments[position] = Evaluate(search.Arguments[position], frame);
        var start = arguments.Length > 1 ? arguments[1].Scalar : list.Count - 1;
        if (arguments.Length == 2 && start >= list.Count) throw new SharpestPanicException("List.LastIndexOf 范围越界。");
        if (list.Count == 0) return new(TypeSymbol.Int, -1);
        var count = arguments.Length == 3 ? arguments[2].Scalar : start + 1;
        if ((uint)start >= (uint)list.Count || (uint)count > (uint)(start + 1))
            throw new SharpestPanicException("List.LastIndexOf 范围越界。");
        var element = ((ListTypeSymbol)search.Receiver.Type).ElementType;
        for (var offset = 0; offset < count; offset++)
        {
            var index = (int)start - offset;
            if (SequenceValuesEqual(list.Buffer.Object!.Fields[index], arguments[0], element, search.Equality)) return new(TypeSymbol.Int, index);
        }
        return new(TypeSymbol.Int, -1);
    }
}
