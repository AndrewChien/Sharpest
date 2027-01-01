namespace Sharpest.Compiler;

// A may analysis over owned paths, separate from definite initialization.
internal sealed partial class DropStateAnalysis
{
    private readonly HashSet<LirInstruction> emptyDrops = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LirCall, HashSet<int>> emptyOutputs = new(ReferenceEqualityComparer.Instance);
    public static DropStateAnalysis Empty { get; } = new();
    private DropStateAnalysis() { }
    public bool CanSkipDrop(LirInstruction instruction) => emptyDrops.Contains(instruction);
    public bool CanSkipOutputDrop(LirCall call, int index) => emptyOutputs.TryGetValue(call, out var outputs) && outputs.Contains(index);

    public static DropStateAnalysis Analyze(LirFunction function)
    {
        if (!function.Slots.Any(slot => !slot.Type.IsCopy && slot.Type is not SpanTypeSymbol)) return Empty;
        var paths = new Paths(function);
        var reachable = DefiniteAssignment.Reachable(function);
        var predecessors = function.Blocks.ToDictionary(block => block.Id, _ => new List<int>());
        foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
            foreach (var successor in Successors(block.Terminator)) predecessors[successor].Add(block.Id);
        var parameters = function.Slots.Where(slot => slot.IsParameter && slot.Mode != ParameterMode.Out)
            .SelectMany(slot => paths.Under(Root(slot))).ToHashSet();
        var inputs = function.Blocks.ToDictionary(block => block.Id, _ => new HashSet<MovePath>());
        var outputs = function.Blocks.ToDictionary(block => block.Id, _ => new HashSet<MovePath>());
        bool changed;
        do
        {
            changed = false;
            foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
            {
                var incoming = block.Id == 0 ? new HashSet<MovePath>(parameters) : [];
                foreach (var predecessor in predecessors[block.Id]) incoming.UnionWith(outputs[predecessor]);
                var outgoing = new HashSet<MovePath>(incoming);
                foreach (var instruction in block.Instructions) paths.Apply(instruction, outgoing);
                if (!incoming.SetEquals(inputs[block.Id]) || !outgoing.SetEquals(outputs[block.Id])) changed = true;
                inputs[block.Id] = incoming;
                outputs[block.Id] = outgoing;
            }
        } while (changed);

        var result = new DropStateAnalysis();
        foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
        {
            var state = new HashSet<MovePath>(inputs[block.Id]);
            foreach (var instruction in block.Instructions)
            {
                var target = instruction switch
                {
                    LirDrop { Slot.OwnsValue:true } drop => new Place(drop.Slot, []),
                    LirStorageDead { Slot.OwnsValue:true } dead => new Place(dead.Slot, []),
                    LirMove move => new Place(move.Target, []),
                    LirLoad { Source.Type.IsCopy:false } load => new Place(load.Target, []),
                    LirStore { IsInitialization:false, Value.Type.IsCopy:false } store => store.Target,
                    _ => null
                };
                if (target is not null && paths.IsEmpty(target, state)) result.emptyDrops.Add(instruction);
                if (instruction is LirCall call)
                    for (var index = 0; index < call.Arguments.Count; index++)
                        if (call.Function.Parameters[index].Mode == ParameterMode.Out &&
                            !call.Function.Parameters[index].Type.IsCopy && paths.IsEmpty(call.Arguments[index].Reference!, state))
                        {
                            if (!result.emptyOutputs.TryGetValue(call, out var outputDrops)) result.emptyOutputs.Add(call, outputDrops = []);
                            outputDrops.Add(index);
                        }
                paths.Apply(instruction, state);
            }
        }
        return result;
    }

    private static IEnumerable<int> Successors(LirTerminator terminator) => terminator switch
    {
        LirBranch { Condition.Slot: null } branch => [branch.Condition.Constant != 0 ? branch.WhenTrue : branch.WhenFalse],
        _ => terminator.Successors
    };

}
