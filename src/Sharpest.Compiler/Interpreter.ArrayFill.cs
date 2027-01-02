namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue FillArray(HirSpanFill fill, Frame frame)
    {
        RuntimeValue? array = null, value = null;
        var start = 0;
        var count = 0;
        foreach (var position in fill.ArgumentEvaluationOrder!)
            switch (position)
            {
                case 0: array = BorrowPlace(fill.Receiver, frame).Read().RequireInitialized(); break;
                case 1: value = Evaluate(fill.Value, frame); break;
                case 2: start = (int)Evaluate(fill.StartIndex!, frame).Scalar; break;
                case 3: count = (int)Evaluate(fill.Count!, frame).Scalar; break;
            }
        var size = SequenceLength(array!);
        if (fill.Count is null) count = size;
        if ((uint)start > (uint)size || (uint)count > (uint)(size - start))
            throw new SharpestPanicException("Array.Fill 范围越界。");
        for (var offset = 0; offset < count; offset++)
        {
            Step();
            array!.WithField(start + offset, value!);
        }
        return new(TypeSymbol.Void);
    }
}
