namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ConvertAllInList(HirListConvertAll conversion, Frame frame)
    {
        var source = BorrowPlace(conversion.Receiver, frame).Read().RequireInitialized().List!;
        var converter = Evaluate(conversion.Converter, frame).Callable!;
        var count = source.Count;
        var result = new RuntimeValue(conversion.Type, List: new(AllocateListBuffer(conversion.ListType, count)));
        expressionRoots.Peek().Add(result);
        for (var index = 0; index < count; index++)
        {
            var item = source.Buffer.Object!.Fields[index];
            var converted = Call(converter, [new RuntimeArgument(item)]).Value!;
            AddToList(conversion.ListType, result.List!, converted);
        }
        return result;
    }
}
