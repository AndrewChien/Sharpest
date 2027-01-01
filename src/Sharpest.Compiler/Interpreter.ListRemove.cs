namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue RemoveFromList(HirListRemove remove, Frame frame)
    {
        var list = BorrowPlace(remove.Receiver, frame).Read().RequireInitialized().List!;
        var item = Evaluate(remove.Item, frame).Scalar;
        for (var index = 0; index < list.Count; index++)
        {
            var fields = list.Buffer.Object!.Fields;
            if (!NumericTypes.ValueEquals(fields[index].Scalar, item, ((ListTypeSymbol)remove.Receiver.Type).ElementType)) continue;
            for (var next = index; next < list.Count - 1; next++) fields[next] = fields[next + 1];
            list.Count--;
            fields[list.Count] = RuntimeValue.Uninitialized(((ListTypeSymbol)remove.Receiver.Type).ElementType);
            return new(TypeSymbol.Bool, 1);
        }
        return new(TypeSymbol.Bool, 0);
    }
}
