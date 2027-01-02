using Sharpest.Ownership;

namespace Sharpest.Compiler;

internal static class SourceOwnership
{
    public static void Check(LirProgram program, DiagnosticBag diagnostics)
    {
        foreach (var function in program.Functions)
        {
            if (!function.Slots.Any(s => !s.Type.IsCopy || s.IsBorrowed || s.Type.IsBorrowedValue) &&
                !function.Blocks.SelectMany(b => b.Instructions).Any(i => i is LirBorrowStart)) continue;
            var locations = new Dictionary<string, SourceLocation>();
            var blocks = new List<OwnershipBlock>();
            foreach (var block in function.Blocks)
            {
                var operations = new List<OwnershipOperation>();
                if (block.Id == 0)
                    foreach (var parameter in function.Slots.Where(s => s.IsPermissionRoot || s.IsStackBuffer || s.IsParameter && (s.Mode != ParameterMode.Out || s.Type.IsCopy)))
                    {
                        var site = $"parameter:{parameter.Id}";
                        locations.Add(site, parameter.Location);
                        // This marks an incoming value valid; it is not a runtime allocation.
                        operations.Add(new Allocate(Name(parameter), parameter.Type.Name, site));
                    }
                for (var i = 0; i < block.Instructions.Count; i++)
                {
                    var instruction = block.Instructions[i];
                    var site = $"{block.Id}:{i}";
                    locations.Add(site, instruction.Location);
                    if (instruction is not LirMove and not LirCall)
                        foreach (var input in instruction.Inputs)
                            if (input.Slot is { } source) operations.Add(new ReadOwner(Name(source), site));
                    switch (instruction)
                    {
                        case LirStorageLive live:
                            // Copy storage exists before all its fields are initialized; DA checks actual reads.
                            operations.Add(live.Slot.Type.IsCopy || live.Slot.IsBorrowed ? new Allocate(Name(live.Slot), "storage", site)
                                : new ResetOwner(Name(live.Slot), site));
                            break;
                        case LirStorageDead dead:
                            if (dead.Slot.IsBorrowed || dead.Slot.IsParameter && dead.Slot.Type.IsBorrowedValue) operations.Add(new CheckInitialized(Name(dead.Slot), site));
                            else operations.Add(new DropOwner(Name(dead.Slot), site));
                            break;
                        case LirDrop drop:
                            operations.Add(new DropOwner(Name(drop.Slot), site));
                            break;
                        case LirNewView view:
                            operations.AddRange(Access(view.Source, new ReadOwner(Name(view.Source.Canonical.Root), site, Path(view.Source)), site));
                            break;
                        case LirViewUse view:
                            operations.AddRange(Access(view.Source, new ReadOwner(Name(view.Source.Canonical.Root), site, Path(view.Source)), site));
                            break;
                        case LirElementAddress element:
                            operations.AddRange(Access(element.Array, new ReadOwner(Name(element.Array.Canonical.Root), site, Path(element.Array)), site));
                            break;
                        case LirBinarySearch search:
                            operations.AddRange(Access(search.Source, new ReadOwner(Name(search.Source.Canonical.Root), site, Path(search.Source)), site));
                            break;
                        case LirIndexOfAny search:
                            operations.AddRange(Access(search.Source, new ReadOwner(Name(search.Source.Canonical.Root), site, Path(search.Source)), site));
                            break;
                        case LirIndexOfAnyValues search:
                            operations.AddRange(Access(search.Source, new ReadOwner(Name(search.Source.Canonical.Root), site, Path(search.Source)), site));
                            operations.AddRange(Access(search.Values, new ReadOwner(Name(search.Values.Canonical.Root), site, Path(search.Values)), site));
                            break;
                        case LirSequenceEqual equal:
                            operations.AddRange(Access(equal.Left, new ReadOwner(Name(equal.Left.Canonical.Root), site, Path(equal.Left)), site));
                            operations.AddRange(Access(equal.Right, new ReadOwner(Name(equal.Right.Canonical.Root), site, Path(equal.Right)), site));
                            break;
                        case LirSpanSort sort:
                            operations.AddRange(Access(sort.TargetView, new WriteOwner(Name(sort.TargetView.Canonical.Root), site, Path(sort.TargetView)), site));
                            break;
                        case LirSpanReverse reverse:
                            operations.AddRange(Access(reverse.TargetView, new WriteOwner(Name(reverse.TargetView.Canonical.Root), site, Path(reverse.TargetView)), site));
                            break;
                        case LirSpanFill fill:
                            operations.AddRange(Access(fill.TargetView, new WriteOwner(Name(fill.TargetView.Canonical.Root), site, Path(fill.TargetView)), site));
                            break;
                        case LirSpanCopy copy:
                            operations.AddRange(Access(copy.Source, new ReadOwner(Name(copy.Source.Canonical.Root), site, Path(copy.Source)), site));
                            operations.AddRange(Access(copy.TargetView, new WriteOwner(Name(copy.TargetView.Canonical.Root), site, Path(copy.TargetView)), site));
                            break;
                        case LirSpanToArray copy:
                            operations.AddRange(Access(copy.Source, new ReadOwner(Name(copy.Source.Canonical.Root), site, Path(copy.Source)), site));
                            break;
                        case LirArrayLength length:
                            operations.AddRange(Access(length.Array, new ReadOwner(Name(length.Array.Canonical.Root), site, Path(length.Array)), site));
                            break;
                        case LirListCapacity capacity:
                            operations.AddRange(Access(capacity.List, new ReadOwner(Name(capacity.List.Canonical.Root), site, Path(capacity.List)), site));
                            break;
                        case LirListRemoveRange removeRange:
                            operations.AddRange(Access(removeRange.List, new WriteOwner(Name(removeRange.List.Canonical.Root), site, Path(removeRange.List)), site));
                            break;
                        case LirListRemoveAt remove:
                            operations.AddRange(Access(remove.List, new WriteOwner(Name(remove.List.Canonical.Root), site, Path(remove.List)), site));
                            break;
                        case LirListClear clear:
                            operations.AddRange(Access(clear.List, new WriteOwner(Name(clear.List.Canonical.Root), site, Path(clear.List)), site));
                            break;
                        case LirListEnsureCapacity reserve:
                            operations.AddRange(Access(reserve.List, new WriteOwner(Name(reserve.List.Canonical.Root), site, Path(reserve.List)), site));
                            break;
                        case LirListSetCapacity set:
                            operations.AddRange(Access(set.List, new WriteOwner(Name(set.List.Canonical.Root), site, Path(set.List)), site));
                            break;
                        case LirListTrimExcess trim:
                            operations.AddRange(Access(trim.List, new WriteOwner(Name(trim.List.Canonical.Root), site, Path(trim.List)), site));
                            break;
                        case LirListInsert insert:
                            operations.AddRange(Access(insert.List, new WriteOwner(Name(insert.List.Canonical.Root), site, Path(insert.List)), site));
                            if (!insert.Item.Type.IsCopy && insert.Item.Slot is { } inserted)
                                operations.Add(new ConsumeOwner(Name(inserted), site));
                            break;
                        case LirCollectionCopy copy:
                            operations.AddRange(Access(copy.Source, new ReadOwner(Name(copy.Source.Canonical.Root), site, Path(copy.Source)), site));
                            operations.AddRange(Access(copy.Target, new WriteOwner(Name(copy.Target.Canonical.Root), site, Path(copy.Target)), site));
                            break;
                        case LirListInitializeCount count:
                            operations.AddRange(Access(count.List, new WriteOwner(Name(count.List.Canonical.Root), site, Path(count.List)), site));
                            break;
                        case LirListAdd add:
                            operations.AddRange(Access(add.List, new WriteOwner(Name(add.List.Canonical.Root), site, Path(add.List)), site));
                            if (!add.Value.Type.IsCopy && add.Value.Slot is { } added)
                                operations.Add(new ConsumeOwner(Name(added), site));
                            break;
                        case LirListAddRange range:
                            if (range.Source is { } rangeSource)
                                operations.AddRange(Access(rangeSource, new ReadOwner(Name(rangeSource.Canonical.Root), site, Path(rangeSource)), site));
                            operations.AddRange(Access(range.List, new WriteOwner(Name(range.List.Canonical.Root), site, Path(range.List)), site));
                            break;
                        case LirListInsertRange insertedRange:
                            if (insertedRange.Source is { } insertedSource)
                                operations.AddRange(Access(insertedSource, new ReadOwner(Name(insertedSource.Canonical.Root), site, Path(insertedSource)), site));
                            operations.AddRange(Access(insertedRange.List, new WriteOwner(Name(insertedRange.List.Canonical.Root), site, Path(insertedRange.List)), site));
                            break;
                        case LirVariant variant:
                            if (variant.Payload is { Type.IsCopy: false, Slot: { } payload })
                                operations.Add(new ConsumeOwner(Name(payload), site));
                            break;
                        case LirVariantUnwrap unwrap:
                            if (!unwrap.Source.Type.IsCopy) operations.Add(new ConsumeOwner(Name(unwrap.Source.Slot!), site));
                            break;
                        case LirVariantPeek peek:
                            operations.AddRange(Access(peek.Source, new ReadOwner(Name(peek.Source.Canonical.Root), site, Path(peek.Source)), site));
                            break;
                        case LirVariantAddress address:
                            operations.AddRange(Access(address.Source, new ReadOwner(Name(address.Source.Canonical.Root), site, Path(address.Source)), site));
                            break;
                        case LirVariantTest test:
                            operations.AddRange(Access(test.Source, new ReadOwner(Name(test.Source.Canonical.Root), site, Path(test.Source)), site));
                            break;
                        case LirIntoIterator iteration:
                            operations.Add(new ConsumeOwner(Name(iteration.Source.Slot!), site));
                            break;
                        case LirIteratorHasNext next:
                            operations.AddRange(Access(next.Iterator, new ReadOwner(Name(next.Iterator.Canonical.Root), site, Path(next.Iterator)), site));
                            break;
                        case LirIteratorNext next:
                            operations.AddRange(Access(next.Iterator, new WriteOwner(Name(next.Iterator.Canonical.Root), site, Path(next.Iterator)), site));
                            break;
                        case LirIntoArray conversion:
                            operations.Add(new ConsumeOwner(Name(conversion.Source.Slot!), site));
                            break;
                        case LirConsoleWrite output:
                            operations.AddRange(Access(output.Source, new ReadOwner(Name(output.Source.Canonical.Root), site, Path(output.Source)), site));
                            break;
                        case LirStringSnapshot text:
                            operations.AddRange(Access(text.Source, new ReadOwner(Name(text.Source.Canonical.Root), site, Path(text.Source)), site));
                            break;
                        case LirStringAppend text:
                            operations.AddRange(Access(text.Target, new WriteOwner(Name(text.Target.Canonical.Root), site, Path(text.Target)), site));
                            break;
                        case LirStringInterpolation text:
                            foreach (var part in text.TextInputs)
                                operations.AddRange(Access(part, new ReadOwner(Name(part.Canonical.Root), site, Path(part)), site));
                            break;
                        case LirStringConcat text:
                            operations.AddRange(Access(text.Left, new ReadOwner(Name(text.Left.Canonical.Root), site, Path(text.Left)), site));
                            operations.AddRange(Access(text.Right, new ReadOwner(Name(text.Right.Canonical.Root), site, Path(text.Right)), site));
                            break;
                        case LirStringFromUtf8 text:
                            operations.Add(new ConsumeOwner(Name(text.Bytes.Slot!), site));
                            break;
                        case LirMove move:
                            if (move.Value.Slot!.Mode == ParameterMode.In)
                                diagnostics.Report("OWN2006", "不能从 in 参数移动拥有值；请使用借用参数或显式构造独立对象。", move.Location);
                            operations.Add(new Move(Name(move.Value.Slot!), Name(move.Target), site));
                            break;
                        case LirCopy copy when !copy.Target.Type.IsCopy:
                            throw new InvalidOperationException("拥有值不能用 LirCopy 复制。");
                        case LirLoad load:
                            if (load.Source.Type.IsCopy)
                                operations.AddRange(Access(load.Source, new ReadOwner(Name(load.Source.Canonical.Root), site, Path(load.Source)), site));
                            else
                            {
                                if (load.Source.HasElementSource)
                                    diagnostics.Report("SHP3014", "不能按值移出数组或视图的拥有元素及其拥有字段；请通过正常返回前恢复有效值的 ref 函数替换。", load.Location);
                                foreach (var origin in load.Source.Sources)
                                {
                                    var ownerType = origin.Canonical.Root.Type;
                                    foreach (var field in origin.Canonical.Fields)
                                    {
                                        if (ownerType is NamedTypeSymbol { Disposer: not null })
                                            diagnostics.Report("SHP3070", "不能移出带释放钩子对象的拥有字段；请借用或通过恢复有效值的 ref 函数替换。", load.Location);
                                        ownerType = field.Type;
                                    }
                                }
                                if (load.Source.Root.Mode == ParameterMode.In)
                                    diagnostics.Report("OWN2006", "不能从 in 参数移动拥有字段。", load.Location);
                                operations.AddRange(Access(load.Source, new TakeField(Name(load.Source.Canonical.Root), Path(load.Source), Name(load.Target), site), site));
                            }
                            break;
                        case LirStore store:
                            operations.AddRange(Access(store.Target, store.Target.ElementDepth is not null
                                ? new WriteOwner(Name(store.Target.Canonical.Root), site, Path(store.Target))
                                : new InitializeField(Name(store.Target.Canonical.Root), Path(store.Target), site), site));
                            if (!store.Value.Type.IsCopy && store.Value.Slot is { } moved)
                                operations.Add(new ConsumeOwner(Name(moved), site));
                            break;
                        case LirBorrowStart borrow:
                            var sources = borrow.Source.Sources.Select(p => new BorrowSource(Name(p.Canonical.Root), Path(p), p.ThroughLoan)).ToArray();
                            operations.Add(new Borrow(borrow.Loan, Name(borrow.Source.Canonical.Root),
                                borrow.Mode is ParameterMode.Ref or ParameterMode.Out ? BorrowKind.Exclusive : BorrowKind.Shared, site, Path(borrow.Source), borrow.AddressOnly, borrow.TwoPhase, sources[0].ParentLoan, Output: borrow.Mode == ParameterMode.Out,
                                Alternatives: sources.Length == 1 ? null : sources));
                            break;
                        case LirBorrowActivate activate:
                            operations.Add(new ActivateLoan(activate.Loan, site));
                            break;
                        case LirBorrowEnd end:
                            operations.Add(new EndLoan(end.Loan, site));
                            break;
                        case LirCall call:
                            for (var argumentIndex = 0; argumentIndex < call.Arguments.Count; argumentIndex++)
                            {
                                var argument = call.Arguments[argumentIndex];
                                if (argument.StorageLoan is { } storage)
                                    operations.Add(call.Function.Parameters[argumentIndex].Mode == ParameterMode.Ref
                                        ? new WriteLoan(storage, site) : new ReadLoan(storage, site));
                                if (argument.Loan is { } loan)
                                {
                                    if (call.Function.Parameters[argumentIndex].Mode == ParameterMode.Out)
                                        operations.AddRange(Access(argument.Reference! with { ThroughLoan = loan },
                                            new InitializeField(Name(argument.Reference!.Canonical.Root), Path(argument.Reference), site), site));
                                    else operations.Add((argument.StorageLoan is null && call.Function.Parameters[argumentIndex].Mode == ParameterMode.Ref || call.Function.Parameters[argumentIndex].Type is SpanTypeSymbol { ReadOnly: false })
                                        ? new WriteLoan(loan, site) : new ReadLoan(loan, site));
                                }
                                else if (argument.Value is { Slot: { } source } value)
                                    operations.Add(value.Type.IsCopy ? new ReadOwner(Name(source), site) : new ConsumeOwner(Name(source), site));
                            }
                            break;
                    }
                    if (instruction.Destination is { } destination && instruction is not LirMove and not LirLoad { Source.Type.IsCopy: false })
                        operations.Add(new Allocate(Name(destination), destination.Type.Name, site,
                            HandleOnly: instruction is LirAllocate && destination.IsConstructingObject));
                }
                var endSite = $"{block.Id}:return";
                locations.Add(endSite, block.Terminator.Location);
                if (block.Terminator is LirReturn { ViewSource: { } viewSource })
                    operations.AddRange(Access(viewSource, function.Symbol.ReturnType is SpanTypeSymbol { ReadOnly: false }
                        ? new WriteOwner(Name(viewSource.Canonical.Root), endSite, Path(viewSource))
                        : new ReadOwner(Name(viewSource.Canonical.Root), endSite, Path(viewSource)), endSite));
                if (block.Terminator is LirReturn { Reference: { } reference })
                    operations.AddRange(Access(reference, function.Symbol.ReturnMode == ParameterMode.Ref
                        ? new WriteOwner(Name(reference.Canonical.Root), endSite, Path(reference))
                        : new ReadOwner(Name(reference.Canonical.Root), endSite, Path(reference)), endSite));
                foreach (var value in block.Terminator.Inputs)
                    if (value.Slot is { } source)
                        operations.Add(value.Type.IsCopy || value.Type is SpanTypeSymbol ? new ReadOwner(Name(source), endSite) : new ConsumeOwner(Name(source), endSite));
                OwnershipTerminator terminator = block.Terminator switch
                {
                    LirGoto jump => new OwnershipGoto(jump.Target),
                    LirBranch { Condition.Slot: null } branch =>
                        new OwnershipGoto(branch.Condition.Constant != 0 ? branch.WhenTrue : branch.WhenFalse),
                    LirBranch branch => new OwnershipBranch($"b{block.Id}", branch.WhenTrue, branch.WhenFalse),
                    _ => new OwnershipReturn()
                };
                blocks.Add(new(block.Id, operations, terminator));
            }
            var places = function.Blocks.SelectMany(b => b.Instructions).Select(i => i switch
                { LirListInsertRange insertedBatch => insertedBatch.List, LirListAddRange a => a.List, LirCollectionCopy c => c.Source, LirListInitializeCount c => c.List,
                    LirLoad l => l.Source, LirStore s => s.Target, LirBorrowStart b => b.Source,
                    LirConsoleWrite output => output.Source, LirStringSnapshot t => t.Source, LirStringAppend t => t.Target,
                    LirVariantAddress a => a.Source, LirVariantPeek p => p.Source, LirVariantTest v => v.Source, LirIteratorNext n => n.Iterator, LirIteratorHasNext n => n.Iterator, LirListInsert insertedList => insertedList.List, LirListAdd a => a.List, LirListClear c => c.List, LirListRemoveAt r => r.List, LirListRemoveRange r => r.List, LirListEnsureCapacity r => r.List, LirListSetCapacity r => r.List, LirListTrimExcess r => r.List, LirListCapacity c => c.List, LirElementAddress e => e.Array, LirArrayLength l => l.Array, LirSpanToArray c => c.Source, LirSpanCopy c => c.Source, LirSpanReverse r => r.TargetView, LirSpanFill f => f.TargetView, LirSequenceEqual e => e.Left, LirIndexOfAny s => s.Source, LirNewView v => v.Source, LirViewUse v => v.Source, _ => null })
                .OfType<Place>().Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirSpanCopy>().Select(c => c.TargetView))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirSequenceEqual>().Select(e => e.Right))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirIndexOfAnyValues>().SelectMany(s => new[] { s.Source, s.Values }))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirBinarySearch>().Select(s => s.Source))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirSpanSort>().Select(s => s.TargetView))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirCollectionCopy>().Select(c => c.Target))
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirListAddRange>().Select(c => c.Source).OfType<Place>())
                .Concat(function.Blocks.SelectMany(b => b.Instructions).OfType<LirListInsertRange>().Select(c => c.Source).OfType<Place>())
                .Concat(function.Blocks.Select(b => b.Terminator).OfType<LirReturn>()
                    .SelectMany(r => new[] { r.Reference, r.ViewSource }).OfType<Place>())
                .SelectMany(p => p.Sources).ToLookup(p => p.Canonical.Root);
            var result = OwnershipChecker.Check(new(function.Slots.Select(s => Local(s, places[s])).ToArray(), blocks));
            foreach (var diagnostic in result.Diagnostics)
                diagnostics.Report(diagnostic.Code, diagnostic.Message, locations[diagnostic.Site]);
        }
    }

    private static OwnerLocal Local(Slot slot, IEnumerable<Place> places)
    {
        if (slot.Type.IsCopy) return new(Name(slot));
        var paths = new Dictionary<string, OwnerPath>(StringComparer.Ordinal);
        Add(slot.Type, "", expandClass: true);
        foreach (var place in places)
        {
            var path = "";
            foreach (var field in place.Canonical.Fields)
            {
                path = path.Length == 0 ? field.Index.ToString() : path + "." + field.Index;
                Add(field.Type, path, expandClass: true);
            }
        }
        return new(Name(slot), paths.Values.ToArray());

        void Add(TypeSymbol type, string path, bool expandClass)
        {
            if (type is ArrayTypeSymbol or ListTypeSymbol or IteratorTypeSymbol or VariantTypeSymbol or StringTypeSymbol) { paths[path] = new(path, IsHandle: true); return; }
            if (type is not NamedTypeSymbol named) { paths[path] = new(path); return; }
            if (!named.IsStruct)
            {
                paths[path] = new(path, IsHandle: true);
                if (!expandClass) return;
            }
            foreach (var field in named.Fields)
                Add(field.Type, path.Length == 0 ? field.Index.ToString() : path + "." + field.Index, expandClass: false);
        }
    }

    private static string Path(Place place) => string.Join('.', place.Canonical.Fields.Select(f => f.Index));
    private static IEnumerable<OwnershipOperation> Access(Place place, OwnershipOperation operation, string site)
    {
        var sources = place.Sources;
        var conditional = sources.Select(p => (p.Canonical.Root.Id, Path(p))).Distinct().Skip(1).Any();
        foreach (var source in sources)
        {
            var owner = Name(source.Canonical.Root);
            var path = Path(source);
            OwnershipOperation access = operation switch
            {
                ReadOwner read => read with { Owner = owner, Path = path },
                WriteOwner write => write with { Owner = owner, Path = path },
                TakeField take => take with { Source = owner, Path = path, Conditional = conditional },
                InitializeField initialize => initialize with { Owner = owner, Path = path, Conditional = conditional },
                _ => throw new InvalidOperationException("没有对应的来源位置访问。")
            };
            yield return source.ThroughLoan is { } loan ? new AccessThroughLoan(loan, access, site) : access;
        }
    }
    private static string Name(Slot slot) => $"{slot.Name}#{slot.Id}";
}
