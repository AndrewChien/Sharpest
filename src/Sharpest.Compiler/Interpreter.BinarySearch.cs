namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue BinarySearch(HirBinarySearch search, Frame frame)
    {
        var view = BorrowPlace(search.Receiver, frame).Read().RequireInitialized().View!;
        RuntimeValue? comparer = null;
        RuntimeValue needle = null!;
        var start = 0;
        var count = view.Length;
        if (search.Index is not null)
        {
            foreach (var position in search.ArgumentEvaluationOrder!)
                switch (position)
                {
                    case 0: start = (int)Evaluate(search.Index, frame).Scalar; break;
                    case 1: count = (int)Evaluate(search.Count!, frame).Scalar; break;
                    case 2: needle = Evaluate(search.Value, frame); break;
                    case 3 when search.Comparer is not null: comparer = Evaluate(search.Comparer, frame); break;
                }
            if ((uint)start > (uint)view.Length || (uint)count > (uint)(view.Length - start))
                throw new SharpestPanicException("List.BinarySearch 范围越界。");
        }
        else
        {
            if (search.ComparerFirst) comparer = Evaluate(search.Comparer!, frame);
            needle = Evaluate(search.Value, frame);
            if (search.Comparer is not null && !search.ComparerFirst) comparer = Evaluate(search.Comparer, frame);
        }
        var state = comparer is null ? null : new RuntimePlace(new Cell(comparer), []);
        var needleState = search.Comparable is not null && search.NeedleReceiver ? new RuntimePlace(new Cell(needle), []) : null;
        var element = ((SpanTypeSymbol)search.Receiver.Type).ElementType;
        var low = start;
        var high = start + count - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var item = view.Storage.ReadField(view.Offset + middle);
            long order;
            if (search.Comparable is { } comparable)
                order = Call(comparable, [new RuntimeArgument(null, needleState ?? new RuntimePlace(new Cell(item), [])),
                    new RuntimeArgument(search.NeedleReceiver ? item : needle)]).Value!.Scalar;
            else if (search.Compare is { } compare)
                order = Call(compare, [new RuntimeArgument(null, state), new RuntimeArgument(item), new RuntimeArgument(needle)]).Value!.Scalar;
            else order = NumericTypes.IsFloating(element)
                ? NumericTypes.Decode(item.Scalar, element).CompareTo(NumericTypes.Decode(needle.Scalar, element))
                : IntegerTypes.Value(item.Scalar, element).CompareTo(IntegerTypes.Value(needle.Scalar, element));
            if (order == 0) return new(TypeSymbol.Int, middle);
            if (search.Comparable is not null && search.NeedleReceiver ? order > 0 : order < 0) low = middle + 1;
            else high = middle - 1;
        }
        return new(TypeSymbol.Int, ~low);
    }
}
