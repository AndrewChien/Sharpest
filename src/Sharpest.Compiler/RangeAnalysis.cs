namespace Sharpest.Compiler;

internal readonly record struct IntRange(long Min, long Max)
{
    public static IntRange Full => new(int.MinValue, int.MaxValue);
    public static IntRange Constant(long value) => new(value, value);
    public bool IsEmpty => Min > Max;
    public IntRange Join(IntRange other) => new(Math.Min(Min, other.Min), Math.Max(Max, other.Max));
    public IntRange Intersect(IntRange other) => new(Math.Max(Min, other.Min), Math.Min(Max, other.Max));
    public IntRange Widen(IntRange next) => new(next.Min < Min ? int.MinValue : Min,
        next.Max > Max ? int.MaxValue : Max);

    public static IntRange Binary(BinaryOperator operation, IntRange left, IntRange right)
    {
        switch (operation)
        {
            case BinaryOperator.Add: return Checked(left.Min + right.Min, left.Max + right.Max);
            case BinaryOperator.Subtract: return Checked(left.Min - right.Max, left.Max - right.Min);
            case BinaryOperator.Multiply:
                var products = new[] { left.Min * right.Min, left.Min * right.Max,
                    left.Max * right.Min, left.Max * right.Max };
                return Checked(products.Min(), products.Max());
            case BinaryOperator.Remainder when right.Min == right.Max && right.Min > 0:
                if (left.Min == left.Max) return Constant(left.Min % right.Min);
                var magnitude = right.Min - 1;
                return new(left.Min >= 0 ? 0 : -magnitude, left.Max <= 0 ? 0 : magnitude);
            case BinaryOperator.BitAnd:
                if (right.Min == right.Max && right.Min >= 0) return new(0, right.Max);
                if (left.Min == left.Max && left.Min >= 0) return new(0, left.Max);
                return Full;
            case BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or
                BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual:
                return new(0, 1);
            default: return Full;
        }
    }

    public static IntRange Unary(UnaryOperator operation, IntRange value) => operation switch
    {
        UnaryOperator.Identity => value,
        UnaryOperator.Negate => Checked(-value.Max, -value.Min),
        UnaryOperator.Complement => new(-value.Max - 1, -value.Min - 1),
        UnaryOperator.Not => new(0, 1),
        UnaryOperator.WidenSByte => value.Intersect(new(sbyte.MinValue, sbyte.MaxValue)),
        UnaryOperator.WidenShort => value.Intersect(new(short.MinValue, short.MaxValue)),
        UnaryOperator.WidenUShort => value.Intersect(new(0, ushort.MaxValue)),
        UnaryOperator.NarrowSByte => Narrow(value, TypeSymbol.SByte),
        UnaryOperator.NarrowShort => Narrow(value, TypeSymbol.Short),
        UnaryOperator.NarrowUShort => Narrow(value, TypeSymbol.UShort),
        UnaryOperator.WidenByte => value.Intersect(new(0, 255)),
        UnaryOperator.NarrowByte => value.Min == value.Max ? Constant(value.Min & 255)
            : value.Min >= 0 && value.Max <= 255 ? value : new(0, 255),
        UnaryOperator.WidenChar => value.Intersect(new(0, 65535)),
        UnaryOperator.NarrowChar => value.Min == value.Max ? Constant(value.Min & 65535)
            : value.Min >= 0 && value.Max <= 65535 ? value : new(0, 65535),
        _ => Full
    };

    private static IntRange Narrow(IntRange value, TypeSymbol type) => value.Min == value.Max
        ? Constant(IntegerTypes.Truncate((int)value.Min, type))
        : IntegerTypes.Fits(value.Min, type) && IntegerTypes.Fits(value.Max, type)
            ? value : new((long)IntegerTypes.Minimum(type), (long)IntegerTypes.Maximum(type));

    // Arithmetic is unchecked in the language. An interval that could wrap loses its bounds.
    private static IntRange Checked(long min, long max) =>
        min >= int.MinValue && max <= int.MaxValue ? new(min, max) : Full;
}

internal static class RangeAnalysis
{
    public static IReadOnlySet<LirBinary> UnsignedRemainders(LirFunction function)
    {
        var incoming = new State?[function.Blocks.Count];
        var updates = new int[incoming.Length];
        var pending = new Queue<int>();
        var queued = new bool[incoming.Length];
        incoming[0] = new State(function.Slots.Count);
        pending.Enqueue(0);
        queued[0] = true;
        var visits = 0;
        while (pending.TryDequeue(out var id))
        {
            // No partial result is used if this bounded compile-time analysis fails to converge.
            if (++visits > function.Blocks.Count * 128L) return new HashSet<LirBinary>();
            queued[id] = false;
            Visit(function.Blocks[id], incoming[id]!, (target, state) => Propagate(id, target, state), null);
        }

        var result = new HashSet<LirBinary>(ReferenceEqualityComparer.Instance);
        foreach (var block in function.Blocks)
            if (incoming[block.Id] is { } state) Visit(block, state, null, result);
        return result;

        void Propagate(int source, int target, State candidate)
        {
            if (incoming[target] is { } current)
            {
                var joined = current.Join(candidate);
                if (current.SameAs(joined)) return;
                // Widen on backward edges, leaving forward branch restrictions intact.
                incoming[target] = target <= source && ++updates[target] > 8 ? current.Widen(joined) : joined;
            }
            else incoming[target] = candidate;
            if (queued[target]) return;
            pending.Enqueue(target);
            queued[target] = true;
        }
    }

    private static void Visit(LirBlock block, State input, Action<int, State>? propagate,
        HashSet<LirBinary>? result)
    {
        var facts = new BlockFacts(input);
        foreach (var instruction in block.Instructions)
        {
            if (instruction is LirBinary { Operator: BinaryOperator.Remainder } remainder &&
                remainder.Right.Slot is null && remainder.Right.Constant > 0 &&
                facts.Read(remainder.Left).Min >= 0) result?.Add(remainder);
            facts.Apply(instruction);
        }
        if (propagate is null) return;
        switch (block.Terminator)
        {
            case LirGoto jump: propagate(jump.Target, facts.Values); break;
            case LirBranch branch:
                if (facts.Branch(branch.Condition, true) is { } whenTrue) propagate(branch.WhenTrue, whenTrue);
                if (facts.Branch(branch.Condition, false) is { } whenFalse) propagate(branch.WhenFalse, whenFalse);
                break;
        }
    }

    private sealed class State
    {
        private readonly IntRange[] ranges;
        public State(int count) => ranges = Enumerable.Repeat(IntRange.Full, count).ToArray();
        private State(IntRange[] ranges) => this.ranges = ranges;
        public int Count => ranges.Length;
        public IntRange this[int id] { get => ranges[id]; set => ranges[id] = value; }
        public State Clone() => new((IntRange[])ranges.Clone());
        public bool SameAs(State other) => ranges.AsSpan().SequenceEqual(other.ranges);
        public State Join(State other) => new(ranges.Select((range, i) => range.Join(other[i])).ToArray());
        public State Widen(State next) => new(ranges.Select((range, i) => range.Widen(next[i])).ToArray());
    }

    private sealed record ValueFact(IntRange Range, int? Token);
    private sealed record Comparison(BinaryOperator Operator, ValueFact Left, ValueFact Right)
    {
        public Comparison Invert() => this with { Operator = Operator switch
        {
            BinaryOperator.Equal => BinaryOperator.NotEqual,
            BinaryOperator.NotEqual => BinaryOperator.Equal,
            BinaryOperator.Less => BinaryOperator.GreaterOrEqual,
            BinaryOperator.LessOrEqual => BinaryOperator.Greater,
            BinaryOperator.Greater => BinaryOperator.LessOrEqual,
            BinaryOperator.GreaterOrEqual => BinaryOperator.Less,
            _ => throw new InvalidOperationException()
        } };
    }

    private sealed class BlockFacts
    {
        public State Values { get; }
        private readonly int[] tokens;
        private readonly Dictionary<int, Comparison> comparisons = [];
        private int nextToken;

        public BlockFacts(State input)
        {
            Values = input.Clone();
            tokens = Enumerable.Range(0, input.Count).ToArray();
            nextToken = input.Count;
        }

        public IntRange Read(Operand operand) => NumericTypes.IsFloating(operand.Type) || IntegerTypes.Is64(operand.Type) ? IntRange.Full : operand.Slot is { } slot
            ? Values[slot.Id] : IntRange.Constant(operand.Constant);
        private ValueFact Capture(Operand operand) => new(Read(operand),
            operand.Slot is { } slot ? tokens[slot.Id] : null);

        public void Apply(LirInstruction instruction)
        {
            switch (instruction)
            {
                case LirStorageLive live: Write(live.Slot, IntRange.Full); break;
                case LirStorageDead dead: Write(dead.Slot, IntRange.Full); break;
                case LirMove move:
                    Write(move.Value.Slot!, IntRange.Full);
                    Write(move.Target, IntRange.Full);
                    break;
                case LirAllocate allocation: Write(allocation.Target, IntRange.Full); break;
                case LirDrop drop: Write(drop.Slot, IntRange.Full); break;
                case LirCopy copy: Copy(copy.Target, copy.Value); break;
                case LirDefault value:
                    Write(value.Target, IntegerTypes.IsInteger(value.Target.Type) || value.Target.Type == TypeSymbol.Bool
                        ? IntRange.Constant(0) : IntRange.Full);
                    break;
                case LirLoad load when load.Source.Fields.Count == 0 && load.Source.ElementDepth is null && load.Source.Alternatives is null:
                    Copy(load.Target, Operand.From(load.Source.Root));
                    break;
                case LirLoad load: Write(load.Target, IntRange.Full); break;
                case LirStore store when store.Target.Alternatives is not null:
                    foreach (var candidate in store.Target.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirStore store when store.Target.Fields.Count == 0 && store.Target.ElementDepth is null:
                    Copy(store.Target.Root, store.Value);
                    break;
                // Field reads stay unknown, so partial and whole aggregate writes cannot leave stale field facts.
                case LirStore: break;
                case LirNewList list: Write(list.Target, IntRange.Full); break;
                case LirListCapacity capacity: Write(capacity.Target, new(0, int.MaxValue)); break;
                case LirListRemoveRange removeRange:
                    foreach (var candidate in removeRange.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListRemoveAt remove:
                    foreach (var candidate in remove.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListClear clear:
                    foreach (var candidate in clear.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListEnsureCapacity reserve:
                    foreach (var candidate in reserve.List.Sources) Write(candidate.Root, IntRange.Full);
                    Write(reserve.Target, new(0, int.MaxValue));
                    break;
                case LirListSetCapacity set:
                    foreach (var candidate in set.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListTrimExcess trim:
                    foreach (var candidate in trim.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListInsert insert:
                    foreach (var candidate in insert.List.Sources) Write(candidate.Root, IntRange.Full);
                    if (!insert.Item.Type.IsCopy && insert.Item.Slot is { } inserted) Write(inserted, IntRange.Full);
                    break;
                case LirCollectionCopy copy:
                    foreach (var candidate in copy.Target.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListInitializeCount count:
                    foreach (var candidate in count.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListAdd add:
                    foreach (var candidate in add.List.Sources) Write(candidate.Root, IntRange.Full);
                    if (!add.Value.Type.IsCopy && add.Value.Slot is { } added) Write(added, IntRange.Full);
                    break;
                case LirListAddRange appended:
                    foreach (var candidate in appended.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirListInsertRange insertedRange:
                    foreach (var candidate in insertedRange.List.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirVariant variant:
                    if (variant.Payload is { Type.IsCopy: false, Slot: { } payload }) Write(payload, IntRange.Full);
                    Write(variant.Target, IntRange.Full);
                    break;
                case LirVariantPeek peek: Write(peek.Target, peek.Target.Type == TypeSymbol.Bool ? new(0, 1) : IntRange.Full); break;
                case LirVariantTest test: Write(test.Target, new(0, 1)); break;
                case LirVariantUnwrap unwrap:
                    if (!unwrap.Source.Type.IsCopy) Write(unwrap.Source.Slot!, IntRange.Full);
                    Write(unwrap.Target, unwrap.Target.Type == TypeSymbol.Bool ? new(0, 1) : IntRange.Full);
                    break;
                case LirIntoIterator iteration:
                    Write(iteration.Source.Slot!, IntRange.Full);
                    Write(iteration.Target, IntRange.Full);
                    break;
                case LirIteratorHasNext next: Write(next.Target, new(0, 1)); break;
                case LirIteratorNext next:
                    foreach (var candidate in next.Iterator.Sources) Write(candidate.Root, IntRange.Full);
                    Write(next.Target, IntRange.Full);
                    break;
                case LirIntoArray conversion:
                    Write(conversion.Source.Slot!, IntRange.Full);
                    Write(conversion.Target, IntRange.Full);
                    break;
                case LirNewArray array: Write(array.Target, IntRange.Full); break;
                case LirStackAlloc stack: Write(stack.Target, IntRange.Full); break;
                case LirSpanToArray copy: Write(copy.Target, IntRange.Full); break;
                case LirIndexOfAny search: Write(search.Target, new(-1, int.MaxValue)); break;
                case LirIndexOfAnyValues search: Write(search.Target, new(-1, int.MaxValue)); break;
                case LirBinarySearch search: Write(search.Target, IntRange.Full); break;
                case LirSequenceEqual equal: Write(equal.Target, new(0, 1)); break;
                case LirSpanSort sort:
                    foreach (var candidate in sort.TargetView.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirSpanReverse reverse:
                    foreach (var candidate in reverse.TargetView.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirSpanFill fill:
                    foreach (var candidate in fill.TargetView.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirSpanCopy copy:
                    foreach (var candidate in copy.TargetView.Sources) Write(candidate.Root, IntRange.Full);
                    if (copy.Result is { } result) Write(result, new(0, 1));
                    break;
                case LirStringLiteral text: Write(text.Target, IntRange.Full); break;
                case LirStringConcat text: Write(text.Target, IntRange.Full); break;
                case LirStringInterpolation text: Write(text.Target, IntRange.Full); break;
                case LirStringAppend text:
                    foreach (var candidate in text.Target.Sources) Write(candidate.Root, IntRange.Full);
                    break;
                case LirStringFromUtf8 text:
                    Write(text.Bytes.Slot!, IntRange.Full);
                    Write(text.Target, IntRange.Full);
                    break;
                case LirNewView view: Write(view.Target, IntRange.Full); break;
                case LirViewCopy view: Write(view.Target, IntRange.Full); break;
                case LirArrayLength length: Write(length.Target, new(0, int.MaxValue)); break;
                case LirCall call:
                    for (var i = 0; i < call.Arguments.Count; i++)
                        if (call.Function.Parameters[i].Mode is ParameterMode.Ref or ParameterMode.Out && call.Arguments[i].Reference is { } reference)
                            foreach (var candidate in reference.Sources) Write(candidate.Root, IntRange.Full);
                    if (call.Target is { } target) Write(target, IntRange.Full);
                    break;
                case LirUnary unary when NumericTypes.IsFloating(unary.Operand.Type) || NumericTypes.IsFloating(unary.Target.Type) || IntegerTypes.IsUInt(unary.Operand.Type) || IntegerTypes.IsUInt(unary.Target.Type) || IntegerTypes.Is64(unary.Operand.Type) || IntegerTypes.Is64(unary.Target.Type):
                    Write(unary.Target, IntRange.Full);
                    break;
                case LirUnary unary:
                    var predicate = unary.Operand.Slot is { } source && comparisons.TryGetValue(source.Id, out var known)
                        ? known : null;
                    var range = IntRange.Unary(unary.Operator, Read(unary.Operand));
                    if (unary.Operator == UnaryOperator.Identity) Copy(unary.Target, unary.Operand);
                    else
                    {
                        Write(unary.Target, range);
                        if (unary.Operator == UnaryOperator.Not && predicate is not null)
                            comparisons[unary.Target.Id] = predicate.Invert();
                    }
                    break;
                case LirBinary binary when NumericTypes.IsFloating(binary.Left.Type) || IntegerTypes.IsUInt(binary.Left.Type) || IntegerTypes.Is64(binary.Left.Type):
                    Write(binary.Target, binary.Target.Type == TypeSymbol.Bool ? new(0, 1) : IntRange.Full);
                    break;
                case LirBinary binary:
                    var left = Capture(binary.Left);
                    var right = Capture(binary.Right);
                    Write(binary.Target, IntRange.Binary(binary.Operator, left.Range, right.Range));
                    if (binary.Operator is BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or
                        BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual)
                        comparisons[binary.Target.Id] = new(binary.Operator, left, right);
                    break;
            }
        }

        private void Write(Slot slot, IntRange range)
        {
            Values[slot.Id] = range;
            tokens[slot.Id] = nextToken++;
            comparisons.Remove(slot.Id);
        }

        private void Copy(Slot target, Operand value)
        {
            var range = Read(value);
            var token = value.Slot is { } source ? tokens[source.Id] : nextToken++;
            var predicate = value.Slot is { } origin && comparisons.TryGetValue(origin.Id, out var known) ? known : null;
            Write(target, range);
            tokens[target.Id] = token;
            if (predicate is not null) comparisons[target.Id] = predicate;
        }

        public State? Branch(Operand condition, bool truth)
        {
            var range = Read(condition);
            if (range.Min == range.Max && (range.Min != 0) != truth) return null;
            var state = Values.Clone();
            if (condition.Slot is not { } slot || !comparisons.TryGetValue(slot.Id, out var comparison)) return state;
            if (!truth) comparison = comparison.Invert();
            var left = comparison.Left.Range;
            var right = comparison.Right.Range;
            switch (comparison.Operator)
            {
                case BinaryOperator.Less:
                    left = left.Intersect(new(int.MinValue, right.Max - 1));
                    right = right.Intersect(new(comparison.Left.Range.Min + 1, int.MaxValue));
                    break;
                case BinaryOperator.LessOrEqual:
                    left = left.Intersect(new(int.MinValue, right.Max));
                    right = right.Intersect(new(comparison.Left.Range.Min, int.MaxValue));
                    break;
                case BinaryOperator.Greater:
                    left = left.Intersect(new(right.Min + 1, int.MaxValue));
                    right = right.Intersect(new(int.MinValue, comparison.Left.Range.Max - 1));
                    break;
                case BinaryOperator.GreaterOrEqual:
                    left = left.Intersect(new(right.Min, int.MaxValue));
                    right = right.Intersect(new(int.MinValue, comparison.Left.Range.Max));
                    break;
                case BinaryOperator.Equal:
                    left = left.Intersect(right);
                    right = left;
                    break;
                case BinaryOperator.NotEqual:
                    if (left.Min == left.Max && right.Min == right.Max && left.Min == right.Min) return null;
                    break;
            }
            return Restrict(comparison.Left, left) && Restrict(comparison.Right, right) ? state : null;

            bool Restrict(ValueFact value, IntRange restriction)
            {
                if (restriction.IsEmpty) return false;
                if (value.Token is not { } token) return true;
                for (var i = 0; i < tokens.Length; i++)
                {
                    if (tokens[i] != token) continue;
                    state[i] = state[i].Intersect(restriction);
                    if (state[i].IsEmpty) return false;
                }
                return true;
            }
        }
    }
}
