namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private bool SequenceValuesEqual(RuntimeValue left, RuntimeValue right, TypeSymbol element, FunctionSymbol? equality)
    {
        if (equality is null) return NumericTypes.ValueEquals(left.Scalar, right.Scalar, element);
        Step();
        return Call(equality, [new RuntimeArgument(null, new RuntimePlace(new Cell(left), [])), new RuntimeArgument(right)]).Value!.Scalar != 0;
    }

    private RuntimeValue IndexOfAny(HirIndexOfAny search, Frame frame)
    {
        var view = BorrowPlace(search.Receiver, frame).Read().RequireInitialized().View!;
        var first = Evaluate(search.First, frame);
        var second = search.Second is null ? null : Evaluate(search.Second, frame);
        var third = search.Third is null ? null : Evaluate(search.Third, frame);
        var element = ((SpanTypeSymbol)search.Receiver.Type).ElementType;
        for (var offset = 0; offset < view.Length; offset++)
        {
            var index = search.Reverse ? view.Length - 1 - offset : offset;
            var item = view.Storage.ReadField(view.Offset + index);
            if (SequenceValuesEqual(item, first, element, search.Equality) ||
                second is not null && SequenceValuesEqual(item, second, element, search.Equality) ||
                third is not null && SequenceValuesEqual(item, third, element, search.Equality))
                return new(search.Type, search.ReturnsFound ? 1 : index);
        }
        return new(search.Type, search.ReturnsFound ? 0 : -1);
    }

    private RuntimeValue IndexOfAnyValues(HirIndexOfAnyValues search, Frame frame)
    {
        var view = BorrowPlace(search.Receiver, frame).Read().RequireInitialized().View!;
        var needles = BorrowPlace(search.Values, frame).Read().RequireInitialized().View!;
        var element = ((SpanTypeSymbol)search.Receiver.Type).ElementType;
        if (needles.Length == 0) return new(TypeSymbol.Int, -1);
        for (var offset = 0; offset < view.Length; offset++)
        {
            var index = search.Reverse ? view.Length - 1 - offset : offset;
            for (var candidate = 0; candidate < needles.Length; candidate++)
                if (SequenceValuesEqual(view.Storage.ReadField(view.Offset + index),
                    needles.Storage.ReadField(needles.Offset + candidate), element, search.Equality))
                    return new(TypeSymbol.Int, index);
        }
        return new(TypeSymbol.Int, -1);
    }

    private RuntimeValue SequenceEqual(HirSequenceEqual equal, Frame frame)
    {
        var left = BorrowPlace(equal.Left, frame).Read().RequireInitialized().View!;
        var right = BorrowPlace(equal.Right, frame).Read().RequireInitialized().View!;
        var same = left.Length == right.Length;
        for (var index = 0; same && index < left.Length; index++)
            same = SequenceValuesEqual(left.Storage.ReadField(left.Offset + index),
                right.Storage.ReadField(right.Offset + index), ((SpanTypeSymbol)equal.Left.Type).ElementType, equal.Equality);
        return new(TypeSymbol.Bool, same ? 1 : 0);
    }
}
