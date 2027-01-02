namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue FindAllInList(HirListPredicateQuery query, Frame frame)
    {
        RuntimeValue source = null!, match = null!;
        if (query.Receiver.Type is not ArrayTypeSymbol) source = BorrowPlace(query.Receiver, frame).Read().RequireInitialized();
        foreach (var position in query.ArgumentEvaluationOrder)
            if (position == -1) source = BorrowPlace(query.Receiver, frame).Read().RequireInitialized();
            else match = Evaluate(query.Arguments[position], frame);
        var type = (ListTypeSymbol)query.Type;
        var result = new RuntimeValue(type, List: new(AllocateListBuffer(type, 0)));
        // Retain the growing initialized prefix across callbacks and nested expressions.
        expressionRoots.Peek().Add(result);
        var count = SequenceLength(source);
        for (var index = 0; index < count; index++)
        {
            var item = source.ReadField(index);
            if (Call(match.Callable!, [new RuntimeArgument(item)]).Value!.Scalar != 0)
                AddToList(type, result.List!, item);
        }
        return result;
    }
}
