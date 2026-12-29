namespace Sharpest.Ownership;

public sealed record ResourceTraceResult(IReadOnlyList<string> Events, int AllocationCount, int DropCount, int TransferCount = 0);

// Concrete execution is independent of the checker's abstract initialization states and liveness solver.
public static class ResourceTrace
{
    public static ResourceTraceResult Run(OwnershipProgram program, Func<string, bool>? chooseBranch = null,
        int stepLimit = 10_000)
    {
        if (program.Locals.Any(l => l.Paths is not null) || program.Blocks.SelectMany(b => b.Operations)
            .Any(o => o is Allocate { HandleOnly: true } or TakeField or InitializeField or AccessThroughLoan or Borrow { AddressOnly: true } or Borrow { Output: true } or Borrow { Alternatives: not null }))
            throw new InvalidOperationException("此单资源 IR 轨迹不解释字段图；源码字段资源轨迹由独立 HIR 执行器核对。");
        var check = OwnershipChecker.Check(program);
        if (!check.Success) throw new InvalidOperationException(string.Join("\n", check.Diagnostics));
        var owners = program.Locals.ToDictionary(l => l.Name, _ => (int?)null, StringComparer.Ordinal);
        var loans = new Dictionary<string, int>(StringComparer.Ordinal);
        var resources = new Dictionary<int, string>();
        var live = new HashSet<int>();
        var events = new List<string>();
        var allocations = 0;
        var drops = 0;
        var transfers = 0;
        var blocks = program.Blocks.ToDictionary(b => b.Id);
        var id = 0;
        while (true)
        {
            Step();
            var block = blocks[id];
            foreach (var operation in block.Operations)
            {
                Step();
                switch (operation)
                {
                    case Allocate allocate:
                        Drop(allocate.Owner);
                        var resource = ++allocations;
                        owners[allocate.Owner] = resource;
                        resources.Add(resource, allocate.Resource);
                        live.Add(resource);
                        events.Add($"allocate:{allocate.Resource}#{resource}:{allocate.Owner}");
                        break;
                    case Move move:
                        var moving = Get(move.Source);
                        if (move.Source != move.Target)
                        {
                            Drop(move.Target);
                            owners[move.Source] = null;
                            owners[move.Target] = moving;
                            events.Add($"move:{move.Source}->{move.Target}");
                        }
                        break;
                    case ReadOwner read: _ = Get(read.Owner); break;
                    case CheckInitialized checkInitialized: _ = Get(checkInitialized.Owner); break;
                    case WriteOwner write: _ = Get(write.Owner); break;
                    case DisposeOwner dispose: _ = Get(dispose.Owner); Drop(dispose.Owner); break;
                    case DropOwner drop: Drop(drop.Owner); break;
                    case ResetOwner reset:
                        if (owners[reset.Owner] is not null) throw new InvalidOperationException("存储重启时仍拥有资源。");
                        break;
                    case ConsumeOwner consume:
                        var transferred = Get(consume.Owner);
                        owners[consume.Owner] = null;
                        live.Remove(transferred);
                        transfers++;
                        events.Add($"transfer:{resources[transferred]}#{transferred}:{consume.Owner}");
                        break;
                    case Borrow borrow: loans[borrow.Loan] = Get(borrow.Owner); break;
                    case ActivateLoan activate: CheckLoan(activate.Loan); break;
                    case ReadLoan read: CheckLoan(read.Loan); break;
                    case WriteLoan write: CheckLoan(write.Loan); break;
                    case EndLoan end: loans.Remove(end.Loan); break;
                }
            }
            switch (block.Terminator)
            {
                case OwnershipGoto jump: id = jump.Target; break;
                case OwnershipBranch branch:
                    if (chooseBranch is null) throw new InvalidOperationException("有分支的资源轨迹需要指定路径选择器。");
                    id = chooseBranch(branch.Condition) ? branch.WhenTrue : branch.WhenFalse;
                    break;
                case OwnershipReturn:
                    foreach (var local in program.Locals.Reverse()) Drop(local.Name);
                    if (live.Count != 0) throw new InvalidOperationException("资源轨迹检测到泄漏。");
                    return new(events, allocations, drops, transfers);
                default: throw new InvalidOperationException("未知终结指令。");
            }
        }

        void Step()
        {
            if (--stepLimit < 0) throw new InvalidOperationException("资源轨迹达到步数限制。");
        }

        int Get(string owner)
        {
            var resource = owners[owner] ?? throw new InvalidOperationException($"运行时读取无效拥有者 {owner}。");
            if (!live.Contains(resource)) throw new InvalidOperationException("运行时检测到已释放资源访问。");
            return resource;
        }

        void CheckLoan(string loan)
        {
            if (!loans.TryGetValue(loan, out var resource) || !live.Contains(resource))
                throw new InvalidOperationException($"运行时检测到失效借用 {loan}。");
        }

        void Drop(string owner)
        {
            if (owners[owner] is not { } resource) return;
            if (!live.Remove(resource)) throw new InvalidOperationException("运行时检测到重复释放。");
            owners[owner] = null;
            drops++;
            events.Add($"drop:{resources[resource]}#{resource}:{owner}");
        }
    }
}
