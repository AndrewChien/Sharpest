namespace Sharpest.Compiler;

internal sealed partial class DropStateAnalysis
{
    private readonly record struct MovePath(int Slot, string Fields)
    {
        public MovePath Field(FieldSymbol field) => new(Slot, Join(Fields, field.Index.ToString()));
        public bool Contains(MovePath other) => Slot == other.Slot &&
            (Fields.Length == 0 || other.Fields == Fields || other.Fields.StartsWith(Fields+".", StringComparison.Ordinal));
    }

    private static string Join(string prefix, string suffix) => prefix.Length == 0 ? suffix : suffix.Length == 0 ? prefix : prefix+"."+suffix;
    private static MovePath Root(Slot slot) => new(slot.Id, "");
    private static MovePath Key(Place place) => new(place.Canonical.Root.Id, string.Join('.', place.Canonical.Fields.Select(field => field.Index)));

    private sealed class Paths
    {
        private readonly HashSet<MovePath> atoms = [];
        private readonly HashSet<MovePath> opaque = [];
        private readonly HashSet<MovePath> expanded = [];
        private readonly Dictionary<MovePath, MovePath[]> subtrees = [];

        public Paths(LirFunction function)
        {
            foreach (var slot in function.Slots) Add(slot.Type, Root(slot), expandClass:true);
            foreach (var instruction in function.Blocks.SelectMany(block => block.Instructions))
            {
                IEnumerable<Place> places = instruction switch
                {
                    LirLoad load => new[] { load.Source },
                    LirStore store => [store.Target],
                    LirCall call => call.Arguments.Select(argument => argument.Reference).OfType<Place>(),
                    _ => Enumerable.Empty<Place>()
                };
                foreach (var origin in places.SelectMany(place => place.Sources))
                {
                    var path = Root(origin.Canonical.Root);
                    foreach (var field in origin.Canonical.Fields)
                    {
                        path = path.Field(field);
                        Add(field.Type, path, expandClass:true);
                    }
                }
            }
        }

        private void Add(TypeSymbol type, MovePath path, bool expandClass)
        {
            if (type.IsCopy || type is SpanTypeSymbol) return;
            if (type is not NamedTypeSymbol { IsRefLike:false } named)
            {
                atoms.Add(path);
                opaque.Add(path);
                return;
            }
            if (!named.IsStruct)
            {
                atoms.Add(path); // The object's allocation survives moves of its fields.
                if (!expandClass)
                {
                    if (!expanded.Contains(path)) opaque.Add(path);
                    return;
                }
                expanded.Add(path);
                opaque.Remove(path);
            }
            else if (named.Disposer is not null) atoms.Add(path);
            foreach (var field in named.Fields) Add(field.Type, path.Field(field), expandClass:false);
        }

        public MovePath[] Under(MovePath path)
        {
            if (!subtrees.TryGetValue(path, out var result)) subtrees.Add(path, result = atoms.Where(path.Contains).ToArray());
            return result;
        }

        private bool MayOwn(MovePath path, HashSet<MovePath> state)
        {
            if (atoms.Contains(path)) return state.Contains(path);
            // A class that was not expanded at the source may have more detailed
            // fields at the destination. Preserve unknown children conservatively.
            for (var prefix = path.Fields; ;)
            {
                var ancestor = new MovePath(path.Slot, prefix);
                if (opaque.Contains(ancestor)) return state.Contains(ancestor);
                if (prefix.Length == 0) return false;
                var separator = prefix.LastIndexOf('.');
                prefix = separator < 0 ? "" : prefix[..separator];
            }
        }

        public MovePath[] Capture(Operand value, MovePath target, HashSet<MovePath> state) => value.Type.IsCopy ? []
            : value.Slot is { } source ? Capture(new Place(source, []), target, state) : Under(target);

        public MovePath[] Capture(Place source, MovePath target, HashSet<MovePath> state)
        {
            var origins = source.Sources;
            if (source.HasElementSource || origins.Any(origin => origin.Type != source.Type)) return Under(target);
            return Under(target).Where(destination => origins.Any(origin =>
            {
                var from = Key(origin);
                var suffix = destination.Fields[target.Fields.Length..].TrimStart('.');
                return MayOwn(new(from.Slot, Join(from.Fields, suffix)), state);
            })).ToArray();
        }

        public bool IsEmpty(Place place, HashSet<MovePath> state) => !place.HasElementSource &&
            place.Sources.All(origin => origin.Type == place.Type && !Under(Key(origin)).Any(state.Contains));

        public void Kill(MovePath path, HashSet<MovePath> state) => state.ExceptWith(Under(path));
        public void Fill(MovePath path, HashSet<MovePath> state) => state.UnionWith(Under(path));

        public void Write(Place place, HashSet<MovePath> state)
        {
            foreach (var origin in place.Sources)
                Fill(place.HasElementSource || origin.Type != place.Type ? Root(origin.Root) : Key(origin), state);
        }

        public void Default(TypeSymbol type, MovePath path, HashSet<MovePath> state)
        {
            if (type is not NamedTypeSymbol { IsStruct:true } named) return;
            if (named.Disposer is not null) state.Add(path);
            foreach (var field in named.Fields) Default(field.Type, path.Field(field), state);
        }

        public void Apply(LirInstruction instruction, HashSet<MovePath> state)
        {
            switch (instruction)
            {
                case LirStorageLive live: Kill(Root(live.Slot), state); return;
                case LirStorageDead { Slot.IsBorrowed:false } dead: Kill(Root(dead.Slot), state); return;
                case LirDrop drop: Kill(Root(drop.Slot), state); return;
                case LirMove move:
                    if (move.Target == move.Value.Slot) return;
                    var moving = Capture(move.Value, Root(move.Target), state);
                    Consume(move.Value);
                    Kill(Root(move.Target), state);
                    state.UnionWith(moving);
                    return;
                case LirLoad { Source.Type.IsCopy:false } load:
                    var loaded = Capture(load.Source, Root(load.Target), state);
                    if (!load.Source.HasElementSource && load.Source.Sources is [var origin] && origin.Type == load.Source.Type)
                        Kill(Key(origin), state);
                    Kill(Root(load.Target), state);
                    state.UnionWith(loaded);
                    return;
                case LirStore store:
                    var origins = store.Target.Sources;
                    var exact = !store.Target.HasElementSource && origins.All(place => place.Type == store.Target.Type);
                    var writes = exact ? origins.Select(place => Capture(store.Value, Key(place), state)).ToArray() : [];
                    Consume(store.Value);
                    if (!exact) Write(store.Target, state);
                    else
                    {
                        if (origins.Count == 1) Kill(Key(origins[0]), state);
                        foreach (var written in writes) state.UnionWith(written);
                    }
                    return;
                case LirDefault defaultValue:
                    Kill(Root(defaultValue.Target), state);
                    Default(defaultValue.Target.Type, Root(defaultValue.Target), state);
                    return;
                case LirAllocate allocation:
                    Kill(Root(allocation.Target), state);
                    state.Add(Root(allocation.Target));
                    foreach (var field in allocation.ObjectType.Fields) Default(field.Type, Root(allocation.Target).Field(field), state);
                    return;
                case LirCall call:
                    foreach (var argument in call.Arguments)
                        if (argument.Value is { } argumentValue) Consume(argumentValue);
                    for (var index = 0; index < call.Arguments.Count; index++)
                        if (call.Function.Parameters[index].Mode is ParameterMode.Ref or ParameterMode.Out &&
                            call.Arguments[index].Reference is { } reference) Write(reference, state);
                    break;
                case LirVariant variant:
                    var ownsPayload = variant.Payload is { } payload &&
                        (payload.Slot is not { } slot || Under(Root(slot)).Any(state.Contains));
                    if (variant.Payload is { } input) Consume(input);
                    Kill(Root(variant.Target), state);
                    if (ownsPayload) Fill(Root(variant.Target), state);
                    return;
                case LirVariantUnwrap unwrap:
                    var ownsValue = Under(Root(unwrap.Source.Slot!)).Any(state.Contains);
                    Consume(unwrap.Source);
                    Kill(Root(unwrap.Target), state);
                    if (ownsValue) Fill(Root(unwrap.Target), state);
                    return;
                case LirIntoIterator iteration: Consume(iteration.Source); break;
                case LirIntoArray conversion: Consume(conversion.Source); break;
                case LirListAdd add: Consume(add.Value); Write(add.List, state); break;
                case LirListInsert insert: Consume(insert.Item); Write(insert.List, state); break;
                case LirListAddRange range: Write(range.List, state); break;
                case LirListInsertRange range: Write(range.List, state); break;
                case LirListEnsureCapacity capacity: Write(capacity.List, state); break;
                case LirListSetCapacity set: Write(set.List, state); break;
                case LirListTrimExcess trim: Write(trim.List, state); break;
                case LirStringAppend text: Write(text.Target, state); break;
                case LirStringFromUtf8 text: Consume(text.Bytes); break;
            }
            if (instruction.Destination is { OwnsValue:true } destination) Fill(Root(destination), state);

            void Consume(Operand value)
            {
                if (!value.Type.IsCopy && value.Type is not SpanTypeSymbol && value.Slot is { } slot) Kill(Root(slot), state);
            }
        }
    }
}
