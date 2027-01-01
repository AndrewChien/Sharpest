namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue RemoveAllFromList(HirListRemoveAll remove, Frame frame)
    {
        var list = BorrowPlace(remove.Receiver, frame).Read().RequireInitialized().List!;
        var match = Evaluate(remove.Match, frame).Callable!;
        var count = list.Count;
        var kept = 0;
        for (var read = 0; read < count; read++)
        {
            var fields = list.Buffer.Object!.Fields;
            var item = fields[read];
            if (Call(match, [new RuntimeArgument(item)]).Value!.Scalar != 0) continue;
            if (kept != read) fields[kept] = item;
            kept++;
        }
        list.Count = kept;
        for (var index = kept; index < count; index++)
            list.Buffer.Object!.Fields[index] = RuntimeValue.Uninitialized(((ListTypeSymbol)remove.Receiver.Type).ElementType);
        return new(TypeSymbol.Int, count - kept);
    }
}
