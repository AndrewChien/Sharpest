namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue QueryList(HirListPredicateQuery query, Frame frame)
    {
        if (query.Kind == ListPredicateQueryKind.FindAll) return FindAllInList(query, frame);
        var list = BorrowPlace(query.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new RuntimeValue[query.Arguments.Count];
        foreach (var position in query.ArgumentEvaluationOrder) arguments[position] = Evaluate(query.Arguments[position], frame);
        var reverse = query.Kind is ListPredicateQueryKind.FindLast or ListPredicateQueryKind.FindLastIndex;
        var returnsValue = query.Kind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast;
        var start = arguments.Length > 1 ? arguments[0].Scalar : reverse ? list.Count - 1 : 0;
        if (reverse ? list.Count == 0 ? start != -1 : (uint)start >= (uint)list.Count : (uint)start > (uint)list.Count)
            throw new SharpestPanicException("List 谓词查询范围越界。");
        var available = reverse ? start + 1 : list.Count - start;
        var count = arguments.Length > 2 ? arguments[1].Scalar : available;
        if ((uint)count > (uint)available)
            throw new SharpestPanicException("List 谓词查询范围越界。");
        var match = arguments[^1].Callable!;
        var all = query.Kind == ListPredicateQueryKind.TrueForAll;
        for (var offset = 0; offset < count; offset++)
        {
            var index = reverse ? start - offset : start + offset;
            var item = list.Buffer.Object!.Fields[index];
            var matched = Call(match, [new RuntimeArgument(item)]).Value!.Scalar != 0;
            if (matched == all) continue;
            if (returnsValue) return item;
            return new(query.Type, query.Kind is ListPredicateQueryKind.FindIndex or ListPredicateQueryKind.FindLastIndex ? index : all ? 0 : 1);
        }
        if (returnsValue) return RuntimeValue.Default(query.Type);
        return new(query.Type, query.Kind is ListPredicateQueryKind.FindIndex or ListPredicateQueryKind.FindLastIndex ? -1 : all ? 1 : 0);
    }
}
