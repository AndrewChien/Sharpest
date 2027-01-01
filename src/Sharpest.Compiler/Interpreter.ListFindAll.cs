namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue FindAllInList(HirListPredicateQuery query, Frame frame)
    {
        var source = BorrowPlace(query.Receiver, frame).Read().RequireInitialized().List!;
        var match = Evaluate(query.Arguments[0], frame).Callable!;
        var type = (ListTypeSymbol)query.Type;
        var result = new RuntimeValue(type, List: new(AllocateListBuffer(type, 0)));
        // Retain the growing initialized prefix across callbacks and nested expressions.
        expressionRoots.Peek().Add(result);
        var count = source.Count;
        for (var index = 0; index < count; index++)
        {
            var item = source.Buffer.Object!.Fields[index];
            if (Call(match, [new RuntimeArgument(item)]).Value!.Scalar != 0)
                AddToList(type, result.List!, item);
        }
        return result;
    }
}
