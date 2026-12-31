namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateListAddRange(HirListAddRange add, Frame frame)
    {
        var list = BorrowPlace(add.Receiver, frame).Read().RequireInitialized().List!;
        var source = BorrowPlace(add.Source, frame).Read().RequireInitialized();
        var view = source.View ?? new RuntimeView(source, 0, SequenceLength(source));
        var oldCount = list.Count;
        if ((long)oldCount + view.Length > int.MaxValue) throw new SharpestPanicException("List.AddRange 总长度溢出。");
        var count = oldCount + view.Length;
        ReserveList((ListTypeSymbol)add.Receiver.Type, list, count);
        for (var i = 0; i < view.Length; i++)
        {
            Step();
            list.Buffer.Object!.Fields[oldCount + i] = view.Storage.ReadField(view.Offset + i);
        }
        list.Count = count;
        return new(TypeSymbol.Void);
    }

    private void ReserveList(ListTypeSymbol type, RuntimeList list, int requested)
    {
        var capacity = ListCapacity(list);
        if (requested <= capacity) return;
        var growth = capacity == 0 ? 4 : capacity > int.MaxValue / 2 ? int.MaxValue : capacity * 2;
        var next = Math.Max(growth, requested);
        if (capacity == 0) list.Buffer = AllocateListBuffer(type, next);
        else ResizeBuffer(list.Buffer, next, type.ElementType);
    }
}
