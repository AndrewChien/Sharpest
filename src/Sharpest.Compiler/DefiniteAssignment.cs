namespace Sharpest.Compiler;

internal static class DefiniteAssignment
{
    public static void Check(LirProgram program, DiagnosticBag diagnostics)
    {
        foreach (var function in program.Functions) CheckFunction(function, diagnostics);
    }

    internal static HashSet<int> Reachable(LirFunction function)
    {
        var reachable = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(0);
        while (pending.TryPop(out var id))
            if (reachable.Add(id))
                foreach (var successor in Successors(function.Blocks[id].Terminator)) pending.Push(successor);
        return reachable;
    }

    private static IEnumerable<int> Successors(LirTerminator terminator) => terminator switch
    {
        LirBranch { Condition.Slot: null } branch =>
            [branch.Condition.Constant != 0 ? branch.WhenTrue : branch.WhenFalse],
        _ => terminator.Successors
    };

    private static void CheckFunction(LirFunction function, DiagnosticBag diagnostics)
    {
        var reachable = Reachable(function);
        var predecessors = function.Blocks.ToDictionary(b => b.Id, _ => new List<int>());
        foreach (var block in function.Blocks.Where(b => reachable.Contains(b.Id)))
            foreach (var successor in Successors(block.Terminator)) predecessors[successor].Add(block.Id);

        // A selected scalar address may be initialized on each incoming path
        // even when its alternative roots are not all initialized at the join.
        var referenceRoots = new Dictionary<int, HashSet<int>>();
        foreach (var instruction in function.Blocks.SelectMany(block => block.Instructions)
            .Where(instruction => instruction is LirPlaceAddress or LirReferencePhi)
            .OrderBy(instruction => instruction is LirPlaceAddress address ? address.Target.Id : ((LirReferencePhi)instruction).Target.Id))
        {
            if (instruction is LirPlaceAddress address && IsScalar(address.Target.Type))
                referenceRoots[address.Target.Id] = address.Source.Sources.Select(source => source.Root.Id).ToHashSet();
            else if (instruction is LirReferencePhi phi && IsScalar(phi.Target.Type) &&
                referenceRoots.TryGetValue(phi.WhenTrue.Id, out var first) && referenceRoots.TryGetValue(phi.WhenFalse.Id, out var second))
                referenceRoots[phi.Target.Id] = first.Concat(second).ToHashSet();
        }
        var all = function.Slots.SelectMany(s => Leaves(new Place(s, []))).Concat(referenceRoots.Keys.Select(ReferenceKey)).ToHashSet();
        var parameters = function.Slots.Where(s => s.IsStaticBorrowRoot || s.IsStackBuffer || s.IsParameter && s.Mode != ParameterMode.Out).SelectMany(s => Leaves(new Place(s, []))).ToHashSet();
        var input = function.Blocks.ToDictionary(b => b.Id, _ => new HashSet<string>(all));
        var output = function.Blocks.ToDictionary(b => b.Id, _ => new HashSet<string>(all));
        // LIR places and type layouts are stable during this function analysis. Expand each
        // write once; keep the cached leaf arrays separate from every mutable flow state.
        var writes = function.Blocks.Where(b => reachable.Contains(b.Id)).ToDictionary(b => b.Id,
            b => b.Instructions.Select(ComputeWrites).ToArray());
        bool changed;
        do
        {
            changed = false;
            foreach (var block in function.Blocks.Where(b => reachable.Contains(b.Id)))
            {
                var incoming = block.Id == 0 ? new HashSet<string>(parameters) : new HashSet<string>(all);
                if (block.Id != 0)
                    foreach (var predecessor in predecessors[block.Id]) incoming.IntersectWith(output[predecessor]);
                if (block.SwitchInputBlock is { } switchInput) incoming.IntersectWith(output[switchInput]);
                var outgoing = new HashSet<string>(incoming);
                for (var index = 0; index < block.Instructions.Count; index++)
                {
                    ApplyWrites(writes[block.Id][index], outgoing);
                    ReferenceWrites(block.Instructions[index], outgoing);
                }
                if (!incoming.SetEquals(input[block.Id]) || !outgoing.SetEquals(output[block.Id])) changed = true;
                input[block.Id] = incoming;
                output[block.Id] = outgoing;
            }
        } while (changed);

        foreach (var block in function.Blocks.Where(b => reachable.Contains(b.Id)))
        {
            var initialized = new HashSet<string>(input[block.Id]);
            for (var index = 0; index < block.Instructions.Count; index++)
            {
                var instruction = block.Instructions[index];
                var write = writes[block.Id][index];
                if (instruction is LirStorageLive) initialized.ExceptWith(write.Removed);
                CheckInputs(instruction.Inputs, initialized, instruction.Location, diagnostics);
                if (instruction is LirLoad load) CheckPlace(load.Source, initialized, load.Location, diagnostics);
                if (instruction is LirElementAddress element) CheckPlace(element.Array, initialized, element.Location, diagnostics);
                if (instruction is LirVariantPeek peek) CheckPlace(peek.Source, initialized, peek.Location, diagnostics);
                if (instruction is LirVariantAddress address) CheckPlace(address.Source, initialized, address.Location, diagnostics);
                if (instruction is LirVariantTest test) CheckPlace(test.Source, initialized, test.Location, diagnostics);
                if (instruction is LirIteratorHasNext next) CheckPlace(next.Iterator, initialized, next.Location, diagnostics);
                if (instruction is LirIteratorNext advance) CheckPlace(advance.Iterator, initialized, advance.Location, diagnostics);
                if (instruction is LirListRemoveRange range) CheckPlace(range.List, initialized, range.Location, diagnostics);
                if (instruction is LirListRemoveAt remove) CheckPlace(remove.List, initialized, remove.Location, diagnostics);
                if (instruction is LirListClear clear) CheckPlace(clear.List, initialized, clear.Location, diagnostics);
                if (instruction is LirListInsert insert) CheckPlace(insert.List, initialized, insert.Location, diagnostics);
                if (instruction is LirListAdd add) CheckPlace(add.List, initialized, add.Location, diagnostics);
                if (instruction is LirListAddRange appended)
                {
                    CheckPlace(appended.List, initialized, appended.Location, diagnostics);
                    if (appended.Source is { } rangeSource) CheckPlace(rangeSource, initialized, appended.Location, diagnostics);
                }
                if (instruction is LirListInsertRange insertedRange)
                {
                    CheckPlace(insertedRange.List, initialized, insertedRange.Location, diagnostics);
                    if (insertedRange.Source is { } sourceRange) CheckPlace(sourceRange, initialized, insertedRange.Location, diagnostics);
                }
                if (instruction is LirListInitializeCount count) CheckPlace(count.List, initialized, count.Location, diagnostics);
                if (instruction is LirCollectionCopy collection)
                {
                    CheckPlace(collection.Source, initialized, collection.Location, diagnostics);
                    CheckPlace(collection.Target, initialized, collection.Location, diagnostics);
                }
                if (instruction is LirListEnsureCapacity reserve) CheckPlace(reserve.List, initialized, reserve.Location, diagnostics);
                if (instruction is LirListSetCapacity set) CheckPlace(set.List, initialized, set.Location, diagnostics);
                if (instruction is LirListTrimExcess trim) CheckPlace(trim.List, initialized, trim.Location, diagnostics);
                if (instruction is LirStringInterpolation interpolation)
                    foreach (var part in interpolation.TextInputs) CheckPlace(part, initialized, interpolation.Location, diagnostics);
                if (instruction is LirConsoleWrite consoleWrite) CheckPlace(consoleWrite.Source, initialized, consoleWrite.Location, diagnostics);
                if (instruction is LirStringSnapshot text) CheckPlace(text.Source, initialized, text.Location, diagnostics);
                if (instruction is LirStringAppend append) CheckPlace(append.Target, initialized, append.Location, diagnostics);
                if (instruction is LirListCapacity capacity) CheckPlace(capacity.List, initialized, capacity.Location, diagnostics);
                if (instruction is LirNewView view) CheckPlace(view.Source, initialized, view.Location, diagnostics);
                if (instruction is LirArrayLength length) CheckPlace(length.Array, initialized, length.Location, diagnostics);
                if (instruction is LirSpanToArray copy) CheckPlace(copy.Source, initialized, copy.Location, diagnostics);
                if (instruction is LirSpanReverse reverse) CheckPlace(reverse.TargetView, initialized, reverse.Location, diagnostics);
                if (instruction is LirSpanSort sort) CheckPlace(sort.TargetView, initialized, sort.Location, diagnostics);
                if (instruction is LirSpanFill fill) CheckPlace(fill.TargetView, initialized, fill.Location, diagnostics);
                if (instruction is LirIndexOfAny search) CheckPlace(search.Source, initialized, search.Location, diagnostics);
                if (instruction is LirBinarySearch binarySearch) CheckPlace(binarySearch.Source, initialized, binarySearch.Location, diagnostics);
                if (instruction is LirIndexOfAnyValues searchValues)
                {
                    CheckPlace(searchValues.Source, initialized, searchValues.Location, diagnostics);
                    CheckPlace(searchValues.Values, initialized, searchValues.Location, diagnostics);
                }
                if (instruction is LirSequenceEqual equal)
                {
                    CheckPlace(equal.Left, initialized, equal.Location, diagnostics);
                    CheckPlace(equal.Right, initialized, equal.Location, diagnostics);
                }
                if (instruction is LirSpanCopy transfer)
                {
                    CheckPlace(transfer.Source, initialized, transfer.Location, diagnostics);
                    CheckPlace(transfer.TargetView, initialized, transfer.Location, diagnostics);
                }
                if (instruction is LirBorrowStart borrow)
                {
                    if (borrow.AddressOnly || borrow.Mode == ParameterMode.Out) CheckAddress(borrow.Source, initialized, borrow.Location, diagnostics);
                    else CheckPlace(borrow.Source, initialized, borrow.Location, diagnostics);
                }
                if (instruction is LirStore store)
                    CheckAddress(store.Target, initialized, store.Location, diagnostics);
                ApplyWrites(write, initialized);
                ReferenceWrites(instruction, initialized);
            }
            CheckInputs(block.Terminator.Inputs, initialized, block.Terminator.Location, diagnostics);
            if (block.Terminator is LirReturn { Reference: { } reference })
                CheckPlace(reference, initialized, block.Terminator.Location, diagnostics);
            if (block.Terminator is LirReturn)
                foreach (var parameter in function.Slots.Where(s => s.IsParameter && s.Mode == ParameterMode.Out))
                    CheckPlace(new Place(parameter, []), initialized, block.Terminator.Location, diagnostics);
            if (block.Terminator is LirMissingReturn)
                diagnostics.Report("SHP2002", $"{function.Symbol.FullName} 并非所有正常路径都返回值。", block.Terminator.Location);
            if (block.Terminator is LirSwitchFallthrough)
                diagnostics.Report("SHP3026", "switch 分支不能正常到达末尾；请使用 break、continue 或 return。", block.Terminator.Location);
        }

        void ReferenceWrites(LirInstruction instruction, HashSet<string> initialized)
        {
            var reset = instruction is LirStorageLive live ? live.Slot : (instruction as LirStorageDead)?.Slot;
            if (reset is not null)
                foreach (var (reference, roots) in referenceRoots)
                    if (roots.Contains(reset.Id)) initialized.Remove(ReferenceKey(reference));
            if (instruction is LirPlaceAddress address && referenceRoots.ContainsKey(address.Target.Id) && IsInitialized(address.Source, initialized))
                initialized.Add(ReferenceKey(address.Target.Id));
            else if (instruction is LirReferencePhi phi && referenceRoots.ContainsKey(phi.Target.Id) &&
                reachable.Contains(phi.TrueBlock) && reachable.Contains(phi.FalseBlock) &&
                output[phi.TrueBlock].Contains(ReferenceKey(phi.WhenTrue.Id)) && output[phi.FalseBlock].Contains(ReferenceKey(phi.WhenFalse.Id)))
                initialized.Add(ReferenceKey(phi.Target.Id));
        }
    }

    private static bool IsScalar(TypeSymbol type) => IntegerTypes.IsInteger(type) || type == TypeSymbol.Bool || type is EnumTypeSymbol;

    private static string ReferenceKey(int id) => $"ref:{id}";

    private static bool IsInitialized(Place place, HashSet<string> initialized) =>
        place.AddressReference is { } reference && reference.Type == place.Type && initialized.Contains(ReferenceKey(reference.Id)) ||
        Leaves(place).All(initialized.Contains);

    private readonly record struct WriteEffect(string[] Removed, string[] Added);

    private static void ApplyWrites(WriteEffect write, HashSet<string> initialized)
    {
        initialized.ExceptWith(write.Removed);
        initialized.UnionWith(write.Added);
    }

    private static WriteEffect ComputeWrites(LirInstruction instruction)
    {
        string[] removed = [];
        IEnumerable<string> added = [];
        if (instruction is LirStorageLive live) removed = Leaves(new Place(live.Slot, [])).ToArray();
        // Borrowed inputs still describe caller storage during the return check.
        else if (instruction is LirStorageDead { Slot.IsBorrowed: false } dead &&
            !(dead.Slot.IsParameter && dead.Slot.Type.IsBorrowedValue)) removed = Leaves(new Place(dead.Slot, [])).ToArray();
        else if (instruction is LirStore { Target.ElementDepth: null } store) added = DefiniteWrites(store.Target);
        // Allocation establishes the constructor handle, not the payload invariant.
        else if (instruction is LirAllocate { Target.IsConstructingObject: true } allocation)
            added = [Key(new Place(allocation.Target, []))];
        else if (instruction.Destination is { } destination) added = Leaves(new Place(destination, []));
        if (instruction is LirCall call)
        {
            var outputs = added.ToHashSet();
            for (var i = 0; i < call.Arguments.Count; i++)
                if (call.Function.Parameters[i].Mode == ParameterMode.Out && call.Arguments[i].Reference is { ElementDepth: null } output)
                    outputs.UnionWith(DefiniteWrites(output));
            return new(removed, outputs.ToArray());
        }
        return new(removed, added.ToArray());
    }

    private static IEnumerable<string> DefiniteWrites(Place place)
    {
        var sources = place.Sources;
        var result = Leaves(sources[0]).ToHashSet();
        foreach (var source in sources.Skip(1)) result.IntersectWith(Leaves(source));
        return result;
    }

    private static IEnumerable<string> Leaves(Place place)
    {
        if (place.Alternatives is { } alternatives)
        {
            foreach (var source in alternatives)
                foreach (var leaf in Leaves(source)) yield return leaf;
            yield break;
        }
        if (place.ElementDepth is not null)
        {
            foreach (var leaf in Leaves(place.Canonical)) yield return leaf;
            yield break;
        }
        var prefix = new Place(place.Root, []);
        foreach (var field in place.Fields)
        {
            if (prefix.Type is NamedTypeSymbol { IsStruct: false } &&
                !(prefix.Root.IsConstructingObject && prefix.Fields.Count == 0))
            {
                yield return Key(prefix);
                yield break;
            }
            prefix = prefix.Field(field);
        }
        if (place.Type is NamedTypeSymbol named && (named.IsStruct || place.Root.IsConstructingObject && place.Fields.Count == 0))
        {
            if (!named.IsStruct) yield return Key(place);
            foreach (var field in named.Fields)
                foreach (var leaf in Leaves(place.Field(field))) yield return leaf;
        }
        else yield return Key(place);
    }

    private static string Key(Place place) => $"{place.Root.Id}:{string.Join('.', place.Fields.Select(f => f.Index))}";

    private static void CheckAddress(Place place, HashSet<string> initialized, SourceLocation location,
        DiagnosticBag diagnostics)
    {
        if (place.Alternatives is { } alternatives)
        {
            foreach (var source in alternatives) CheckAddress(source, initialized, location, diagnostics);
            return;
        }
        if (place.ElementDepth is not null) { CheckPlace(place.Canonical, initialized, location, diagnostics); return; }
        var prefix = new Place(place.Root, []);
        foreach (var field in place.Fields)
        {
            if (prefix.Type is NamedTypeSymbol { IsStruct: false })
            {
                // Taking a field address requires the allocated root handle; reading
                // the whole receiver separately requires every initialized payload leaf.
                if (prefix.Root.IsConstructingObject && prefix.Fields.Count == 0)
                {
                    if (!initialized.Contains(Key(prefix)))
                        diagnostics.Report("SHP2001", $"构造位置 {prefix} 尚未分配。", location);
                }
                else CheckPlace(prefix, initialized, location, diagnostics);
            }
            prefix = prefix.Field(field);
        }
    }

    private static void CheckPlace(Place place, HashSet<string> initialized, SourceLocation location, DiagnosticBag diagnostics)
    {
        if (!IsInitialized(place, initialized))
            diagnostics.Report("SHP2001", $"局部位置 {place} 在读取前未确定完整初始化。", location);
    }

    private static void CheckInputs(IEnumerable<Operand> operands, HashSet<string> initialized,
        SourceLocation location, DiagnosticBag diagnostics)
    {
        foreach (var operand in operands)
            if (operand.Slot is { } slot) CheckPlace(new Place(slot, []), initialized, location, diagnostics);
    }
}
