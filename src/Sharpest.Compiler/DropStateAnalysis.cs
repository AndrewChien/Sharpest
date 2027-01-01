namespace Sharpest.Compiler;

// A may analysis: absence proves that a whole slot contains no owned value.
// Field moves and uncertain reference writes deliberately keep the root live.
internal static class DropStateAnalysis
{
    public static IReadOnlySet<LirInstruction> EmptyDrops(LirFunction function)
    {
        if (!function.Slots.Any(slot => slot.OwnsValue)) return new HashSet<LirInstruction>();
        var reachable = DefiniteAssignment.Reachable(function);
        var predecessors = function.Blocks.ToDictionary(block => block.Id, _ => new List<int>());
        foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
            foreach (var successor in Successors(block.Terminator)) predecessors[successor].Add(block.Id);
        var parameters = function.Slots.Where(slot => slot.IsParameter && slot.OwnsValue).Select(slot => slot.Id).ToHashSet();
        var inputs = function.Blocks.ToDictionary(block => block.Id, _ => new HashSet<int>());
        var outputs = function.Blocks.ToDictionary(block => block.Id, _ => new HashSet<int>());
        bool changed;
        do
        {
            changed = false;
            foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
            {
                var incoming = block.Id == 0 ? new HashSet<int>(parameters) : [];
                foreach (var predecessor in predecessors[block.Id]) incoming.UnionWith(outputs[predecessor]);
                var outgoing = new HashSet<int>(incoming);
                foreach (var instruction in block.Instructions) Apply(instruction, outgoing);
                if (!incoming.SetEquals(inputs[block.Id]) || !outgoing.SetEquals(outputs[block.Id])) changed = true;
                inputs[block.Id] = incoming;
                outputs[block.Id] = outgoing;
            }
        } while (changed);

        var empty = new HashSet<LirInstruction>(ReferenceEqualityComparer.Instance);
        foreach (var block in function.Blocks.Where(block => reachable.Contains(block.Id)))
        {
            var state = new HashSet<int>(inputs[block.Id]);
            foreach (var instruction in block.Instructions)
            {
                var target = instruction switch
                {
                    LirDrop drop => drop.Slot,
                    LirStorageDead dead => dead.Slot,
                    LirMove move => move.Target,
                    LirLoad { Source.Type.IsCopy: false } load => load.Target,
                    _ => null
                };
                if (target is { OwnsValue: true } && !state.Contains(target.Id)) empty.Add(instruction);
                Apply(instruction, state);
            }
        }
        return empty;
    }

    private static IEnumerable<int> Successors(LirTerminator terminator) => terminator switch
    {
        LirBranch { Condition.Slot: null } branch => [branch.Condition.Constant != 0 ? branch.WhenTrue : branch.WhenFalse],
        _ => terminator.Successors
    };

    private static void Apply(LirInstruction instruction, HashSet<int> state)
    {
        switch (instruction)
        {
            case LirStorageLive live: state.Remove(live.Slot.Id); break;
            case LirStorageDead dead: state.Remove(dead.Slot.Id); break;
            case LirDrop drop: state.Remove(drop.Slot.Id); break;
            case LirMove move when move.Target != move.Value.Slot: Consume(move.Value); break;
            case LirLoad { Source.Type.IsCopy: false } load:
                // Only an exact whole-slot move proves its source empty. An interior
                // address or one of several possible roots cannot establish this fact.
                if (!load.Source.HasElementSource && load.Source.Sources is [var origin] && origin.Fields.Count == 0 &&
                    origin.Type == load.Source.Type) state.Remove(origin.Root.Id);
                break;
            case LirStore store:
                Consume(store.Value);
                Write(store.Target);
                break;
            case LirCall call:
                foreach (var argument in call.Arguments)
                    if (argument.Value is { } value) Consume(value);
                for (var index = 0; index < call.Arguments.Count; index++)
                    if (call.Function.Parameters[index].Mode is ParameterMode.Ref or ParameterMode.Out &&
                        call.Arguments[index].Reference is { } reference) Write(reference);
                break;
            case LirVariant { Payload: { } payload }: Consume(payload); break;
            case LirVariantUnwrap unwrap: Consume(unwrap.Source); break;
            case LirIntoIterator iteration: Consume(iteration.Source); break;
            case LirIntoArray conversion: Consume(conversion.Source); break;
            case LirListAdd add: Consume(add.Value); break;
            case LirListInsert insert: Consume(insert.Item); break;
            case LirStringFromUtf8 text: Consume(text.Bytes); break;
        }
        if (instruction.Destination is { OwnsValue: true } destination) state.Add(destination.Id);
        if (instruction is LirVariant { Payload: null } variant) state.Remove(variant.Target.Id);

        void Consume(Operand value)
        {
            if (!value.Type.IsCopy && value.Type is not SpanTypeSymbol && value.Slot is { } slot) state.Remove(slot.Id);
        }

        void Write(Place place)
        {
            foreach (var origin in place.Sources)
                if (origin.Root.OwnsValue) state.Add(origin.Root.Id);
        }
    }
}
