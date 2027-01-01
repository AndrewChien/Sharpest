namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue QueryList(HirListPredicateQuery query, Frame frame)
    {
        var list = BorrowPlace(query.Receiver, frame).Read().RequireInitialized().List!;
        var arguments = new RuntimeValue[query.Arguments.Count];
        foreach (var position in query.ArgumentEvaluationOrder) arguments[position] = Evaluate(query.Arguments[position], frame);
        var start = arguments.Length > 1 ? arguments[0].Scalar : 0;
        var count = arguments.Length > 2 ? arguments[1].Scalar : list.Count - start;
        if ((uint)start > (uint)list.Count || (uint)count > (uint)(list.Count - start))
            throw new SharpestPanicException("List 谓词查询范围越界。");
        var match = arguments[^1].Callable!;
        var all = query.Kind == ListPredicateQueryKind.TrueForAll;
        for (var offset = 0; offset < count; offset++)
        {
            var item = list.Buffer.Object!.Fields[start + offset];
            var matched = Call(match, [new RuntimeArgument(item)]).Value!.Scalar != 0;
            if (matched == all) continue;
            return new(query.Type, query.Kind == ListPredicateQueryKind.FindIndex ? start + offset : all ? 0 : 1);
        }
        return new(query.Type, query.Kind == ListPredicateQueryKind.FindIndex ? -1 : all ? 1 : 0);
    }
}
