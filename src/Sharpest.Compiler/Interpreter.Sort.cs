namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue Sort(HirSort sort, Frame frame)
    {
        RuntimeValue target;
        RuntimeValue? value = null;
        var rangeIndex = 0;
        var length = 0;
        if (sort.Receiver.Type is ArrayTypeSymbol)
        {
            RuntimeValue? array = null;
            foreach (var position in sort.ArgumentEvaluationOrder!)
                switch (position)
                {
                    case -1: array = BorrowPlace(sort.Receiver, frame).Read().RequireInitialized(); break;
                    case 0: rangeIndex = (int)Evaluate(sort.Index!, frame).Scalar; break;
                    case 1: length = (int)Evaluate(sort.Count!, frame).Scalar; break;
                    case 2: value = Evaluate(sort.Comparison!, frame); break;
                }
            target = array!;
            var size = SequenceLength(target);
            if (sort.Count is null) length = size;
            if ((uint)rangeIndex > (uint)size || (uint)length > (uint)(size - rangeIndex))
                throw new SharpestPanicException("Array.Sort 范围越界。");
        }
        else
        {
            target = BorrowPlace(sort.Receiver, frame).Read().RequireInitialized();
            length = target.View?.Length ?? target.List!.Count;
            if (sort.Index is not null)
            {
                foreach (var position in sort.ArgumentEvaluationOrder!)
                    switch (position)
                    {
                        case 0: rangeIndex = (int)Evaluate(sort.Index, frame).Scalar; break;
                        case 1: length = (int)Evaluate(sort.Count!, frame).Scalar; break;
                        case 2 when sort.Comparison is not null: value = Evaluate(sort.Comparison, frame); break;
                    }
                if ((uint)rangeIndex > (uint)target.List!.Count || (uint)length > (uint)(target.List.Count - rangeIndex))
                    throw new SharpestPanicException("List.Sort 范围越界。");
            }
            else if (sort.Comparison is not null) value = Evaluate(sort.Comparison, frame);
        }
        var comparison = value?.Callable;
        var state = sort.Compare is null ? null : new RuntimePlace(new Cell(value!), []);
        var storage = target.View?.Storage ?? target.List?.Buffer ?? target;
        var offset = (target.View?.Offset ?? 0) + rangeIndex;
        var element = ((SequenceTypeSymbol)sort.Receiver.Type).ElementType;
        RuntimeValue Read(int index) => storage.ReadField(offset + index);
        void Write(int index, RuntimeValue value) => storage.WithField(offset + index, value);
        bool Less(RuntimeValue left, RuntimeValue right)
        {
            Step();
            if (sort.Comparable is { } comparable)
                return Call(comparable, [new RuntimeArgument(null, new RuntimePlace(new Cell(left), [])), new RuntimeArgument(right)]).Value!.Scalar < 0;
            if (sort.Compare is { } compare) return Call(compare, [new RuntimeArgument(null, state), new RuntimeArgument(left), new RuntimeArgument(right)]).Value!.Scalar < 0;
            if (comparison is not null) return Call(comparison, [new RuntimeArgument(left), new RuntimeArgument(right)]).Value!.Scalar < 0;
            return NumericTypes.IsFloating(element)
                ? NumericTypes.Decode(left.Scalar, element).CompareTo(NumericTypes.Decode(right.Scalar, element)) < 0
                : IntegerTypes.Value(left.Scalar, element) < IntegerTypes.Value(right.Scalar, element);
        }
        void Swap(int first, int second)
        {
            var saved = Read(first);
            Write(first, Read(second));
            Write(second, saved);
        }
        void Sift(int start, int root, int count)
        {
            var value = Read(start + root);
            while (root < count / 2)
            {
                var child = root * 2 + 1;
                if (child + 1 < count && Less(Read(start + child), Read(start + child + 1))) child++;
                if (!Less(value, Read(start + child))) break;
                Write(start + root, Read(start + child));
                root = child;
            }
            Write(start + root, value);
        }
        void Intro(int start, int count, int depth)
        {
            while (count > 16)
            {
                if (depth-- == 0)
                {
                    for (var root = count / 2; root > 0; root--) Sift(start, root - 1, count);
                    for (var last = count - 1; last > 0; last--) { Swap(start, start + last); Sift(start, 0, last); }
                    return;
                }
                var first = Read(start);
                var middle = Read(start + count / 2);
                var lastValue = Read(start + count - 1);
                var ordered = Less(first, middle);
                var lower = ordered ? first : middle;
                var upper = ordered ? middle : first;
                var pivot = Less(upper, lastValue) ? upper : Less(lower, lastValue) ? lastValue : lower;
                var left = start;
                var right = start + count - 1;
                while (left <= right)
                {
                    while (left <= right && Less(Read(left), pivot)) left++;
                    while (right >= left && Less(pivot, Read(right))) right--;
                    if (left <= right) { Swap(left, right); left++; right--; }
                }
                var leftCount = right - start + 1;
                var rightCount = start + count - left;
                // Recurse only into the smaller partition; iterate over the larger one.
                if (leftCount < rightCount) { Intro(start, leftCount, depth); start = left; count = rightCount; }
                else { Intro(left, rightCount, depth); count = leftCount; }
            }
            for (var index = start + 1; index < start + count; index++)
            {
                var value = Read(index);
                var position = index;
                while (position > start && Less(value, Read(position - 1)))
                {
                    Write(position, Read(position - 1));
                    position--;
                }
                Write(position, value);
            }
        }
        var depth = 0;
        for (var size = length; size > 1; size >>= 1) depth += 2;
        Intro(0, length, depth);
        return new(TypeSymbol.Void);
    }
}
