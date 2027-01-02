namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ConvertAllInList(HirListConvertAll conversion, Frame frame)
    {
        RuntimeValue source = null!, converter = null!;
        foreach (var position in conversion.ArgumentEvaluationOrder ?? [0, 1])
            if (position == 0) source = BorrowPlace(conversion.Receiver, frame).Read().RequireInitialized();
            else converter = Evaluate(conversion.Converter, frame);
        var count = SequenceLength(source);
        var result = new RuntimeValue(conversion.Type, List: new(AllocateListBuffer(conversion.ListType, count)));
        expressionRoots.Peek().Add(result);
        for (var index = 0; index < count; index++)
        {
            var item = source.ReadField(index);
            var converted = Call(converter.Callable!, [new RuntimeArgument(item)]).Value!;
            AddToList(conversion.ListType, result.List!, converted);
        }
        return result;
    }
}
