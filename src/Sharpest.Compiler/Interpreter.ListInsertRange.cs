namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateListInsertRange(HirListInsertRange insert, Frame frame)
    {
        var list = BorrowPlace(insert.Receiver, frame).Read().RequireInitialized().List!;
        RuntimeValue ReadSource() => BorrowPlace(insert.Source, frame).Read().RequireInitialized();
        RuntimeValue source;
        int index;
        if (insert.SourceFirst) { source = ReadSource(); index = (int)Evaluate(insert.Index, frame).Scalar; }
        else { index = (int)Evaluate(insert.Index, frame).Scalar; source = ReadSource(); }
        var view = source.View ?? new RuntimeView(source, 0, SequenceLength(source));
        var oldCount = list.Count;
        if ((uint)index > (uint)oldCount) throw new SharpestPanicException("List.InsertRange 下标越界。");
        if ((long)oldCount + view.Length > int.MaxValue) throw new SharpestPanicException("List.InsertRange 总长度溢出。");
        // An independent snapshot keeps the reference implementation simple even
        // when the source is this List and the suffix shift overwrites old slots.
        var values = new RuntimeValue[view.Length];
        for (var i = 0; i < values.Length; i++) { Step(); values[i] = view.Storage.ReadField(view.Offset + i); }
        var count = oldCount + values.Length;
        ReserveList((ListTypeSymbol)insert.Receiver.Type, list, count);
        if (values.Length != 0)
        {
            for (var i = oldCount - 1; i >= index; i--) { Step(); list.Buffer.Object!.Fields[i + values.Length] = list.Buffer.Object.Fields[i]; }
            for (var i = 0; i < values.Length; i++) { Step(); list.Buffer.Object!.Fields[index + i] = values[i]; }
        }
        list.Count = count;
        return new(TypeSymbol.Void);
    }
}
