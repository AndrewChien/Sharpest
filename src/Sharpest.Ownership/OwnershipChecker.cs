namespace Sharpest.Ownership;

public static class OwnershipChecker
{
    [Flags]
    private enum Validity { Uninitialized = 1, Initialized = 2, Moved = 4, Disposed = 8 }
    [Flags]
    private enum LoanPhase { Absent = 1, Reserved = 2, Active = 4 }

    private sealed class State
    {
        public Dictionary<(string Owner, string Path), Validity> Owners { get; } = [];
        public Dictionary<string, LoanPhase> Loans { get; } = new(StringComparer.Ordinal);
        // A conditional move may be repaired only through the same stable selection. Facts are
        // available on every incoming path and invalidated by any intervening write to that leaf.
        public HashSet<(string Loan, string Owner, string Path)> Repairs { get; } = [];

        public State Clone()
        {
            var result = new State();
            foreach (var (name, status) in Owners) result.Owners.Add(name, status);
            foreach (var (name, phase) in Loans) result.Loans.Add(name, phase);
            result.Repairs.UnionWith(Repairs);
            return result;
        }

        public bool Merge(State other)
        {
            var changed = false;
            changed |= Repairs.RemoveWhere(fact => !other.Repairs.Contains(fact)) != 0;
            foreach (var (name, status) in other.Owners)
            {
                var merged = Owners.GetValueOrDefault(name) | status;
                if (merged != Owners.GetValueOrDefault(name)) { Owners[name] = merged; changed = true; }
            }
            foreach (var name in Loans.Keys.Union(other.Loans.Keys).ToArray())
            {
                var previous = Phase(name);
                var merged = previous | other.Phase(name);
                if (merged != previous) { Loans[name] = merged; changed = true; }
            }
            return changed;
        }

        public LoanPhase Phase(string loan) => Loans.GetValueOrDefault(loan, LoanPhase.Absent);

        public void RetainLoans(HashSet<string> live)
        {
            foreach (var name in Loans.Keys.Where(name => !live.Contains(name)).ToArray()) Loans.Remove(name);
            Repairs.RemoveWhere(fact => !live.Contains(fact.Loan));
        }
    }

    public static OwnershipCheckResult Check(OwnershipProgram program)
    {
        var validation = Validate(program);
        if (validation.Count != 0) return new(validation);
        var blocks = program.Blocks.ToDictionary(b => b.Id);
        var declarations = program.Blocks.SelectMany(b => b.Operations).OfType<Borrow>()
            .ToDictionary(b => b.Loan, StringComparer.Ordinal);
        var repairable = declarations.Values.Where(b => b.Kind == BorrowKind.Exclusive && b.Sources.Count > 1 &&
            !b.AddressOnly && b.Sources.SelectMany((a, i) => b.Sources.Skip(i + 1)
                .Select(c => a.Owner == c.Owner && (Contains(a.Path, c.Path) || Contains(c.Path, a.Path)))).All(overlap => !overlap))
            .Select(b => b.Loan).ToHashSet(StringComparer.Ordinal);
        var liveness = ComputeLiveness(program, blocks, declarations);
        var shapes = program.Locals.ToDictionary(l => l.Name, l => l.Paths ?? [new OwnerPath("", IsHandle: true)]);
        var incoming = new Dictionary<int, State>();
        var entry = new State();
        foreach (var local in program.Locals)
            foreach (var path in shapes[local.Name]) entry.Owners.Add((local.Name, path.Path), Validity.Uninitialized);
        incoming.Add(0, entry);
        var pending = new Queue<int>();
        var queued = new HashSet<int> { 0 };
        pending.Enqueue(0);
        var diagnostics = new Dictionary<(string, string, string), OwnershipDiagnostic>();
        while (pending.TryDequeue(out var id))
        {
            queued.Remove(id);
            var state = incoming[id].Clone();
            var block = blocks[id];
            for (var i = 0; i < block.Operations.Count; i++)
            {
                var operation = block.Operations[i];
                state.RetainLoans(liveness[(id, i)]);
                Transfer(operation, state, declarations, shapes, repairable, Report);
            }
            state.RetainLoans(liveness[(id, block.Operations.Count)]);
            foreach (var target in block.Terminator.Successors)
            {
                bool changed;
                if (incoming.TryGetValue(target, out var previous)) changed = previous.Merge(state);
                else { incoming.Add(target, state.Clone()); changed = true; }
                if (changed && queued.Add(target)) pending.Enqueue(target);
            }
        }
        return new(diagnostics.Values.ToArray());

        void Report(string code, string message, string site)
        {
            var diagnostic = new OwnershipDiagnostic(code, message, site);
            diagnostics.TryAdd((code, message, site), diagnostic);
        }
    }

    private static void Transfer(OwnershipOperation operation, State state, Dictionary<string, Borrow> declarations,
        Dictionary<string, IReadOnlyList<OwnerPath>> shapes, HashSet<string> repairable,
        Action<string, string, string> report, string? throughLoan = null)
    {
        switch (operation)
        {
            case AccessThroughLoan access:
                RequireValueLoan(access.Loan, access.Access is not ReadOwner);
                Transfer(access.Access, state, declarations, shapes, repairable,
                    (code, message, _) => report(code, message, operation.Site), access.Loan);
                break;
            case Allocate allocate:
                CheckConflict(allocate.Owner, writing: true);
                if (allocate.HandleOnly)
                {
                    Set(allocate.Owner, "", Validity.Uninitialized);
                    state.Owners[(allocate.Owner, "")] = Validity.Initialized;
                }
                else Set(allocate.Owner, "", Validity.Initialized);
                break;
            case Move move:
                RequireInitialized(move.Source);
                CheckConflict(move.Source, writing: true);
                if (move.Source != move.Target)
                {
                    CheckConflict(move.Target, writing: true);
                    Set(move.Source, "", Validity.Moved);
                    Set(move.Target, "", Validity.Initialized);
                }
                break;
            case TakeField take:
                RequireInitialized(take.Source, take.Path);
                CheckConflict(take.Source, writing: true, take.Path);
                CheckConflict(take.Target, writing: true);
                var taken = take.Conditional && CanRepair(take.Source, take.Path)
                    ? shapes[take.Source].Where(p => Contains(take.Path, p.Path) &&
                        state.Owners[(take.Source, p.Path)] == Validity.Initialized).Select(p => p.Path).ToArray() : [];
                Set(take.Source, take.Path, Validity.Moved, take.Conditional);
                Set(take.Target, "", Validity.Initialized);
                foreach (var path in taken) state.Repairs.Add((throughLoan!, take.Source, path));
                break;
            case InitializeField initialize:
                RequireInitialized(initialize.Owner, initialize.Path, addressOnly: true, includeHandle: false);
                CheckConflict(initialize.Owner, writing: true, initialize.Path);
                var repaired = initialize.Conditional && CanRepair(initialize.Owner, initialize.Path)
                    ? state.Repairs.Where(fact => fact.Loan == throughLoan && fact.Owner == initialize.Owner &&
                        Contains(initialize.Path, fact.Path)).Select(fact => fact.Path).ToArray() : [];
                Set(initialize.Owner, initialize.Path, Validity.Initialized, initialize.Conditional);
                foreach (var path in repaired) state.Owners[(initialize.Owner, path)] = Validity.Initialized;
                break;
            case ReadOwner read:
                RequireInitialized(read.Owner, read.Path);
                CheckConflict(read.Owner, writing: false, read.Path);
                break;
            case WriteOwner write:
                RequireInitialized(write.Owner, write.Path);
                CheckConflict(write.Owner, writing: true, write.Path);
                break;
            case CheckInitialized check:
                // A borrowed parameter's scope ends without accessing or destroying caller storage.
                RequireInitialized(check.Owner);
                break;
            case DisposeOwner dispose:
                RequireInitialized(dispose.Owner);
                CheckConflict(dispose.Owner, writing: true);
                Set(dispose.Owner, "", Validity.Disposed);
                break;
            case DropOwner drop:
                CheckConflict(drop.Owner, writing: true);
                Set(drop.Owner, "", Validity.Disposed);
                break;
            case ResetOwner reset:
                CheckConflict(reset.Owner, writing: true);
                if (shapes[reset.Owner].Any(p => (state.Owners[(reset.Owner, p.Path)] & Validity.Initialized) != 0))
                    report("OWN2005", $"存储 {reset.Owner} 重新开始前仍可能拥有资源。", operation.Site);
                Set(reset.Owner, "", Validity.Uninitialized);
                break;
            case ConsumeOwner consume:
                RequireInitialized(consume.Owner);
                CheckConflict(consume.Owner, writing: true);
                Set(consume.Owner, "", Validity.Moved);
                break;
            case Borrow borrow:
                // The same declaration can execute again on a loop backedge with a new pointer.
                state.Repairs.RemoveWhere(fact => fact.Loan == borrow.Loan);
                foreach (var source in borrow.Sources)
                {
                    if (source.ParentLoan is { } parent)
                        RequireValueLoan(parent, borrow.Kind == BorrowKind.Exclusive);
                    RequireInitialized(source.Owner, source.Path, borrow.AddressOnly || borrow.Output, includeHandle: !borrow.AddressOnly && !borrow.Output);
                    CheckConflict(source.Owner, writing: borrow.Kind == BorrowKind.Exclusive && !borrow.TwoPhase,
                        source.Path, except: source.ParentLoan);
                }
                state.Loans[borrow.Loan] = borrow.TwoPhase ? LoanPhase.Reserved : LoanPhase.Active;
                break;
            case ActivateLoan activate:
                RequireLoan(activate.Loan);
                if (state.Phase(activate.Loan) != LoanPhase.Reserved)
                    report("OWN2007", $"借用 {activate.Loan} 必须在所有路径处于保留阶段才能激活。", operation.Site);
                var activating = declarations[activate.Loan];
                foreach (var source in activating.Sources)
                {
                    if (source.ParentLoan is { } activeParent) RequireValueLoan(activeParent, writing: true);
                    CheckConflict(source.Owner, writing: true, source.Path, except: activate.Loan);
                }
                state.Loans[activate.Loan] = LoanPhase.Active;
                break;
            case ReadLoan read:
                RequireValueLoan(read.Loan, writing: false);
                var reading = declarations[read.Loan];
                foreach (var source in reading.Sources)
                {
                    RequireInitialized(source.Owner, source.Path);
                    CheckConflict(source.Owner, writing: false, source.Path, except: read.Loan);
                }
                break;
            case WriteLoan write:
                RequireValueLoan(write.Loan, writing: true);
                var writing = declarations[write.Loan];
                foreach (var source in writing.Sources)
                {
                    RequireInitialized(source.Owner, source.Path);
                    CheckConflict(source.Owner, writing: true, source.Path, except: write.Loan);
                }
                break;
            case EndLoan end:
                RequireLoan(end.Loan);
                state.Loans.Remove(end.Loan);
                state.Repairs.RemoveWhere(fact => fact.Loan == end.Loan);
                break;
            default: throw new InvalidOperationException($"Unknown ownership operation {operation.GetType().Name}.");
        }

        void Set(string owner, string path, Validity validity, bool conditional = false)
        {
            state.Repairs.RemoveWhere(fact => fact.Owner == owner && Contains(path, fact.Path));
            foreach (var field in shapes[owner].Where(p => Contains(path, p.Path)))
                state.Owners[(owner, field.Path)] = conditional ? state.Owners[(owner, field.Path)] | validity : validity;
        }

        bool CanRepair(string owner, string path) => throughLoan is { } name && repairable.Contains(name) &&
            declarations[name].Sources.Any(source => source.Owner == owner && Contains(source.Path, path));

        void RequireInitialized(string owner, string path = "", bool addressOnly = false, bool includeHandle = true)
        {
            var required = shapes[owner].Where(p => (!addressOnly && Contains(path, p.Path)) ||
                (p.IsHandle && Contains(p.Path, path) && (includeHandle || p.Path != path)));
            if (required.Any(p => state.Owners[(owner, p.Path)] != Validity.Initialized))
                report("OWN2001", $"拥有者 {owner}{(path.Length == 0 ? "" : "." + path)} 未初始化、已移动、已释放或只在部分路径有效。", operation.Site);
        }

        void RequireLoan(string loan)
        {
            if ((state.Phase(loan) & LoanPhase.Absent) != 0)
                report("OWN2004", $"借用 {loan} 尚未建立或已结束。", operation.Site);
        }

        void RequireActiveLoan(string loan)
        {
            RequireLoan(loan);
            if ((state.Phase(loan) & LoanPhase.Reserved) != 0)
                report("OWN2007", $"借用 {loan} 尚未在所有路径激活，不能通过它访问资源。", operation.Site);
        }

        void RequireValueLoan(string loan, bool writing)
        {
            foreach (var name in Ancestors(loan, declarations))
                RequireActiveLoan(name);
            if (writing && declarations[loan].Kind != BorrowKind.Exclusive)
                report("OWN2003", $"不能通过只读借用 {loan} 修改或移动资源。", operation.Site);
        }

        void CheckConflict(string owner, bool writing, string path = "", string? except = null)
        {
            var permitted = (except ?? throughLoan) is { } allowed
                ? Ancestors(allowed, declarations) : new HashSet<string>(StringComparer.Ordinal);
            foreach (var (name, phase) in state.Loans)
            {
                if (permitted.Contains(name) || (phase & (LoanPhase.Reserved | LoanPhase.Active)) == 0) continue;
                var loan = declarations[name];
                // An assignment address depends only on strict ancestor class handles, not their payloads.
                var overlaps = loan.Sources.Any(source => source.Owner == owner && (loan.AddressOnly
                    ? writing && shapes[owner].Any(p => p.IsHandle && p.Path != source.Path &&
                        Contains(p.Path, source.Path) && Contains(path, p.Path))
                    : Contains(path, source.Path) || Contains(source.Path, path)));
                if (overlaps && (writing ||
                    (loan.Kind == BorrowKind.Exclusive && (phase & LoanPhase.Active) != 0)))
                    report("OWN2002", $"对 {owner} 的访问与借用 {name}（起点 {loan.Site}）冲突。", operation.Site);
            }
        }
    }

    private static bool Contains(string parent, string child) => parent.Length == 0 || parent == child ||
        child.StartsWith(parent + ".", StringComparison.Ordinal);

    private static HashSet<string> Ancestors(string loan, Dictionary<string, Borrow> declarations)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(loan);
        while (pending.TryPop(out var name))
            if (result.Add(name))
                foreach (var source in declarations[name].Sources)
                    if (source.ParentLoan is { } parent) pending.Push(parent);
        return result;
    }

    private static Dictionary<(int Block, int Index), HashSet<string>> ComputeLiveness(
        OwnershipProgram program, Dictionary<int, OwnershipBlock> blocks, Dictionary<string, Borrow> declarations)
    {
        var liveIn = program.Blocks.ToDictionary(b => b.Id, _ => new HashSet<string>(StringComparer.Ordinal));
        var points = new Dictionary<(int, int), HashSet<string>>();
        var ancestors = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var block in program.Blocks.Reverse())
            {
                var live = Before(block, recordPoints: false);
                if (!live.SetEquals(liveIn[block.Id])) { liveIn[block.Id] = live; changed = true; }
            }
        } while (changed);
        // Only the converged block entries are needed while iterating. Materialize operation
        // snapshots once afterwards, so no caller can observe or mutate an intermediate set.
        foreach (var block in program.Blocks) Before(block, recordPoints: true);
        return points;

        HashSet<string> Before(OwnershipBlock block, bool recordPoints)
        {
            var live = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in blocks[block.Id].Terminator.Successors) live.UnionWith(liveIn[target]);
            if (recordPoints) points[(block.Id, block.Operations.Count)] = new(live, StringComparer.Ordinal);
            for (var i = block.Operations.Count - 1; i >= 0; i--)
            {
                switch (block.Operations[i])
                {
                    case Borrow borrow:
                        live.Remove(borrow.Loan);
                        foreach (var source in borrow.Sources)
                            if (source.ParentLoan is { } parent) Add(parent);
                        break;
                    case ActivateLoan activate: Add(activate.Loan); break;
                    case ReadLoan read: Add(read.Loan); break;
                    case WriteLoan write: Add(write.Loan); break;
                    case EndLoan end: Add(end.Loan); break;
                    case AccessThroughLoan access: Add(access.Loan); break;
                }
                if (recordPoints) points[(block.Id, i)] = new(live, StringComparer.Ordinal);
            }
            return live;

            void Add(string loan)
            {
                if (!ancestors.TryGetValue(loan, out var parents))
                    ancestors.Add(loan, parents = Ancestors(loan, declarations));
                live.UnionWith(parents);
            }
        }
    }

    private static List<OwnershipDiagnostic> Validate(OwnershipProgram program)
    {
        var diagnostics = new List<OwnershipDiagnostic>();
        var locals = program.Locals.Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        var blocks = program.Blocks.Select(b => b.Id).ToHashSet();
        var borrows = program.Blocks.SelectMany(b => b.Operations).OfType<Borrow>().ToArray();
        var loans = borrows.Select(b => b.Loan).ToHashSet(StringComparer.Ordinal);
        var declarations = borrows.GroupBy(b => b.Loan, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First());
        var stagedLoans = borrows.Where(b => b.TwoPhase).Select(b => b.Loan).ToHashSet(StringComparer.Ordinal);
        var addressLoans = borrows.Where(b => b.AddressOnly).Select(b => b.Loan).ToHashSet(StringComparer.Ordinal);
        if (locals.Count != program.Locals.Count || blocks.Count != program.Blocks.Count ||
            loans.Count != borrows.Length || !blocks.Contains(0))
            diagnostics.Add(new("OWN0001", "IR 要求唯一的拥有者、借用和块身份，且入口块为 0。", "program"));
        foreach (var local in program.Locals.Where(l => l.Paths is not null))
            if (local.Paths!.Select(p => p.Path).Distinct(StringComparer.Ordinal).Count() != local.Paths!.Count)
                diagnostics.Add(new("OWN0001", $"拥有者 {local.Name} 的字段路径必须唯一。", "program"));
        foreach (var borrow in borrows)
        {
            if (borrow.Sources.Count == 0)
                diagnostics.Add(new("OWN0001", "借用必须至少有一个来源。", borrow.Site));
            foreach (var source in borrow.Sources.Where(s => s.ParentLoan is not null))
                if (!declarations.TryGetValue(source.ParentLoan!, out var parent) || parent.AddressOnly ||
                    !parent.Sources.Any(p => p.Owner == source.Owner && Contains(p.Path, source.Path)))
                    diagnostics.Add(new("OWN0001", "重借用必须来自同一拥有者范围内的值借用。", borrow.Site));
        }
        var checkedLoans = new HashSet<string>(StringComparer.Ordinal);
        var activeLoans = new HashSet<string>(StringComparer.Ordinal);
        foreach (var borrow in borrows) CheckCycle(borrow.Loan);

        void CheckCycle(string name)
        {
            if (checkedLoans.Contains(name) || !declarations.TryGetValue(name, out var borrow)) return;
            if (!activeLoans.Add(name))
            {
                diagnostics.Add(new("OWN0001", "借用来源链不能成环。", borrow.Site));
                return;
            }
            foreach (var source in borrow.Sources)
                if (source.ParentLoan is { } parent) CheckCycle(parent);
            activeLoans.Remove(name);
            checkedLoans.Add(name);
        }
        foreach (var block in program.Blocks)
        {
            foreach (var successor in block.Terminator.Successors)
                if (!blocks.Contains(successor)) diagnostics.Add(new("OWN0001", $"不存在块 {successor}。", $"block:{block.Id}"));
            foreach (var operation in block.Operations)
            {
                var access = operation is AccessThroughLoan wrapper ? wrapper.Access : operation;
                if (operation is AccessThroughLoan through)
                {
                    var (owner, path) = through.Access switch
                    {
                        ReadOwner r => (r.Owner, r.Path), WriteOwner w => (w.Owner, w.Path),
                        InitializeField i => (i.Owner, i.Path), TakeField t => (t.Source, t.Path), _ => (null, null)
                    };
                    if (owner is null || !declarations.TryGetValue(through.Loan, out var source) || source.AddressOnly ||
                        !source.Sources.Any(s => s.Owner == owner && Contains(s.Path, path!)))
                        diagnostics.Add(new("OWN0001", "借用访问必须读写其来源范围内的值位置。", operation.Site));
                }
                IEnumerable<string> usedOwners = access switch
                {
                    Allocate a => [a.Owner], Move m => [m.Source, m.Target], TakeField t => [t.Source, t.Target],
                    InitializeField i => [i.Owner], ReadOwner r => [r.Owner], CheckInitialized c => [c.Owner],
                    WriteOwner w => [w.Owner], DisposeOwner d => [d.Owner], Borrow b => b.Sources.Select(s => s.Owner),
                    DropOwner d => [d.Owner], ResetOwner r => [r.Owner], ConsumeOwner c => [c.Owner], _ => []
                };
                foreach (var owner in usedOwners)
                    if (!locals.Contains(owner)) diagnostics.Add(new("OWN0001", $"不存在拥有者 {owner}。", operation.Site));
                if (access is TakeField take && locals.Contains(take.Source) &&
                    (take.Source == take.Target || program.Locals.First(l => l.Name == take.Source).Paths is not { } fields ||
                        !fields.Any(p => Contains(take.Path, p.Path))))
                    diagnostics.Add(new("OWN0001", "字段移动要求已声明的源路径和独立目标拥有者。", operation.Site));
                if (operation is Borrow { Output: true } output && (output.Kind != BorrowKind.Exclusive || output.AddressOnly || !output.TwoPhase))
                    diagnostics.Add(new("OWN0001", "out 初始化借用必须是两阶段独占值位置，不能混作地址保留。", operation.Site));
                if (operation is Borrow { TwoPhase: true, Kind: not BorrowKind.Exclusive })
                    diagnostics.Add(new("OWN0001", "只有独占借用可以分阶段保留和激活。", operation.Site));
                if (operation is Borrow { AddressOnly: true } address && (address.Kind != BorrowKind.Shared || address.TwoPhase))
                    diagnostics.Add(new("OWN0001", "地址保留必须是没有激活阶段的共享保留。", operation.Site));
                var usedLoan = operation switch { ActivateLoan a => a.Loan, ReadLoan r => r.Loan, WriteLoan w => w.Loan, EndLoan e => e.Loan, AccessThroughLoan a => a.Loan, _ => null };
                if (usedLoan is not null && !loans.Contains(usedLoan))
                    diagnostics.Add(new("OWN0001", $"不存在借用 {usedLoan}。", operation.Site));
                if (operation is ReadLoan or WriteLoan && usedLoan is not null && addressLoans.Contains(usedLoan))
                    diagnostics.Add(new("OWN0001", "地址保留不能作为值借用使用。", operation.Site));
                if (operation is ActivateLoan activation && loans.Contains(activation.Loan) &&
                    !stagedLoans.Contains(activation.Loan))
                    diagnostics.Add(new("OWN0001", "只有两阶段借用具有显式激活点。", operation.Site));
            }
        }
        return diagnostics;
    }
}
