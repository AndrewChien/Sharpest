namespace Sharpest.Compiler;

public sealed record Slot(int Id, string Name, TypeSymbol Type, SourceLocation Location, bool IsParameter = false,
    ParameterMode Mode = ParameterMode.Value, bool IsStaticBorrowRoot = false, bool IsStackBuffer = false,
    bool IsConstructingObject = false, bool IsBorrowReferentRoot = false)
{
    public bool IsBorrowed => Mode != ParameterMode.Value;
    public bool IsPermissionRoot => IsStaticBorrowRoot || IsBorrowReferentRoot;
    public bool OwnsValue => !Type.IsCopy && Type is not SpanTypeSymbol && !IsBorrowed;
}
public sealed record ReferenceValue(int Id, TypeSymbol Type);
// A non-owning header used only by the immediately following append lowering.
public sealed record StringSnapshot(int Id);
public sealed record LirPlaceAddress(ReferenceValue Target, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirReferencePhi(ReferenceValue Target, ReferenceValue WhenTrue, int TrueBlock,
    ReferenceValue WhenFalse, int FalseBlock, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
// AddressReference and its path describe the actual pointer; Sources describes every possible owner.
public sealed record Place(Slot Root, IReadOnlyList<FieldSymbol> Fields, string? ThroughLoan = null,
    ReferenceValue? AddressReference = null, int ReferenceDepth = 0, int? ElementDepth = null, Place? Provenance = null,
    IReadOnlyList<Place>? Alternatives = null, bool ElementSource = false)
{
    public TypeSymbol Type => ElementDepth == Fields.Count ? AddressReference!.Type : Fields.Count == 0 ? Root.Type : Fields[^1].Type;
    public Place Canonical => Provenance?.Canonical ?? (ElementDepth is { } depth
        ? new(Root, Fields.Take(depth).ToArray(), ThroughLoan, Alternatives: Alternatives, ElementSource: true) : this);
    public bool HasElementSource => ElementSource || ElementDepth is not null ||
        (Alternatives?.Any(p => p.HasElementSource) ?? false) || Provenance is { HasElementSource: true };
    public IReadOnlyList<Place> Sources => (Alternatives ?? Provenance?.Sources ?? [Canonical])
        .Select(p => ThroughLoan is null ? p : p with { ThroughLoan = ThroughLoan }).ToArray();
    public Place Field(FieldSymbol field) => ElementSource ? this : new(Root, [.. Fields, field], ThroughLoan, AddressReference, ReferenceDepth, ElementDepth, Provenance,
        ElementDepth is not null ? Alternatives : Alternatives?.Select(p => p.Field(field)).ToArray());
    public override string ToString() => Root.Name + string.Concat(Fields.Select(f => "." + f.Name));
}
public readonly record struct Operand(TypeSymbol Type, Slot? Slot, long Constant)
{
    public static Operand From(Slot slot) => new(slot.Type, slot, 0);
    public static Operand Int(int value) => new(TypeSymbol.Int, null, value);
    public static Operand Bool(bool value) => new(TypeSymbol.Bool, null, value ? 1 : 0);
}

public abstract record LirInstruction(SourceLocation Location)
{
    public abstract Slot? Destination { get; }
    public abstract IEnumerable<Operand> Inputs { get; }
}
public sealed record LirStorageLive(Slot Slot, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirStorageDead(Slot Slot, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirCopy(Slot Target, Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirSizeOf(Slot Target, TypeSymbol OperandType, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirMove(Slot Target, Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirAllocate(Slot Target, NamedTypeSymbol ObjectType, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirNewArray(Slot Target, Operand Length, SourceLocation Location,
    bool InitializationOverwritten = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Length];
}
public sealed record LirStackAlloc(Slot Target, Operand Length, SourceLocation Location,
    bool InitializationOverwritten = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Length];
}
public sealed record LirStringLiteral(Slot Target, byte[] Utf8, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirStringFromUtf8(Slot Target, Operand Bytes, FunctionSymbol Validator, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Bytes];
}
public sealed record LirStringConcat(Slot Target, Place Left, Place Right, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record StringInterpolationPart(Place? Text, Operand? Value);
public sealed record LirStringInterpolation(Slot Target, IReadOnlyList<StringInterpolationPart> Parts, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public IEnumerable<Place> TextInputs => Parts.Select(p => p.Text).OfType<Place>();
    public override IEnumerable<Operand> Inputs => Parts.Where(p => p.Value.HasValue).Select(p => p.Value!.Value);
}
public sealed record LirConsoleReadLine(Slot Target, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirConsoleWrite(Place Source, SourceLocation Location, Operand? IsError = null) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => IsError is { } stream ? [stream] : [];
}
public sealed record LirStringSnapshot(StringSnapshot Snapshot, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirStringAppend(Place Target, StringSnapshot Suffix, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirNewList(Slot Target, Operand Capacity, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Capacity];
}
public sealed record LirIndexOfAny(Slot Target, Place Source, Operand First, Operand Second, SourceLocation Location, Operand? Third = null, FunctionSymbol? Equality = null, bool Single = false, bool Reverse = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => Third is { } third ? [First, Second, third] : [First, Second];
}
public sealed record LirBinarySearch(Slot Target, Place Source, Operand Value, SourceLocation Location,
    Operand? Comparer = null, FunctionSymbol? Compare = null, FunctionSymbol? Comparable = null,
    bool NeedleReceiver = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => Comparer is { } comparer ? [Value, comparer] : [Value];
}
public sealed record LirIndexOfAnyValues(Slot Target, Place Source, Place Values, SourceLocation Location, FunctionSymbol? Equality = null, bool Reverse = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirSequenceEqual(Slot Target, Place Left, Place Right, SourceLocation Location, FunctionSymbol? Equality = null) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirSpanSort(Place TargetView, SourceLocation Location, Operand? Comparison = null,
    FunctionSymbol? Compare = null, FunctionSymbol? Comparable = null) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => Comparison is { } comparison ? [comparison] : [];
}
public sealed record LirSpanReverse(Place TargetView, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirSpanFill(Place TargetView, Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirSpanCopy(Slot? Result, Place Source, Place TargetView, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => Result;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirSpanToArray(Slot Target, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirIntoArray(Slot Target, Operand Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Source];
}
public sealed record LirIntoIterator(Slot Target, Operand Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Source];
}
public sealed record LirVariant(Slot Target, int Tag, Operand? Payload, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => Payload is { } value ? [value] : [];
}
public sealed record LirVariantTest(Slot Target, Place Source, int Tag, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirVariantAddress(ReferenceValue Target, Place Source, int Tag, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
// A non-consuming payload observation after its tag has matched. An owning
// target is a compiler-only readonly guard binding; it never owns or drops bytes.
public sealed record LirVariantPeek(Slot Target, Place Source, int Tag, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirVariantUnwrap(Slot Target, Operand Source, int Tag, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Source];
}
public sealed record LirIteratorHasNext(Slot Target, Place Iterator, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirIteratorNext(Slot Target, Place Iterator, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirListAdd(Place List, Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirListInsert(Place List, Operand Index, Operand Item, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Index, Item];
}
public sealed record LirListRemoveRange(Place List, Operand Index, Operand Count, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Index, Count];
}
public sealed record LirListRemoveAt(Place List, Operand Index, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Index];
}
public sealed record LirListClear(Place List, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirListEnsureCapacity(Slot Target, Place List, Operand Capacity, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Capacity];
}
public sealed record LirListCapacity(Slot Target, Place List, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirListSetCapacity(Place List, Operand Capacity, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Capacity];
}
public sealed record LirListTrimExcess(Place List, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirElementAddress(ReferenceValue Target, Place Array, Operand Index, SourceLocation Location,
    bool BoundsProven = false) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Index];
}
public sealed record LirViewCopy(Slot Target, Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirStaticView(Slot Target, byte[] Data, int Length, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
// Check nonnegative i32 indices and accumulated collection lengths before use.
public sealed record LirRangeEndpoint(Operand Value, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirNewView(Slot Target, Place Source, Operand Start, Operand? Length, SourceLocation Location, bool ReverseRange = false) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => Length is { } length ? [Start, length] : [Start];
}
public sealed record LirViewUse(Slot Handle, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Operand.From(Handle)];
}
public sealed record LirArrayLength(Slot Target, Place Array, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirDrop(Slot Slot, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirBorrowStart(string Loan, Place Source, SourceLocation Location, ParameterMode Mode = ParameterMode.In, bool AddressOnly = false, bool TwoPhase = false)
    : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirBorrowActivate(string Loan, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirBorrowEnd(string Loan, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirDefault(Slot Target, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirLoad(Slot Target, Place Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}
public sealed record LirStore(Place Target, Operand Value, SourceLocation Location, bool IsInitialization = false) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Value];
}
public sealed record LirUnary(Slot Target, UnaryOperator Operator, Operand Operand, SourceLocation Location)
    : LirInstruction(Location)
{
    public bool IsChecked { get; init; }
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Operand];
}
public sealed record LirBinary(Slot Target, Operand Left, BinaryOperator Operator, Operand Right, SourceLocation Location)
    : LirInstruction(Location)
{
    public bool IsChecked { get; init; }
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [Left, Right];
}
public sealed record LirArgument(Operand? Value, Place? Reference = null, string? Loan = null, Place? ViewSource = null, string? StorageLoan = null)
{
    public TypeSymbol Type => Reference?.Type ?? Value!.Value.Type;
}
public sealed record LirCall(Slot? Target, FunctionSymbol Function, IReadOnlyList<LirArgument> Arguments, SourceLocation Location,
    ReferenceValue? ReferenceTarget = null, Operand? Callable = null)
    : LirInstruction(Location)
{
    public override Slot? Destination => Target;
    public override IEnumerable<Operand> Inputs => (Callable is { } callable ? new[] { callable } : [])
        .Concat(Arguments.Where(a => a.Value.HasValue).Select(a => a.Value!.Value));
}

public sealed record LirFunctionAddress(Slot Target, FunctionSymbol Function, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot Destination => Target;
    public override IEnumerable<Operand> Inputs => [];
}

public abstract record LirTerminator(SourceLocation Location)
{
    public virtual IEnumerable<int> Successors => [];
    public virtual IEnumerable<Operand> Inputs => [];
}
public sealed record LirGoto(int Target, SourceLocation Location) : LirTerminator(Location)
{
    public override IEnumerable<int> Successors => [Target];
}
public sealed record LirBranch(Operand Condition, int WhenTrue, int WhenFalse, SourceLocation Location)
    : LirTerminator(Location)
{
    public override IEnumerable<int> Successors => [WhenTrue, WhenFalse];
    public override IEnumerable<Operand> Inputs => [Condition];
}
public sealed record LirReturn(Operand? Value, SourceLocation Location, Place? Reference = null, Place? ViewSource = null) : LirTerminator(Location)
{
    public override IEnumerable<Operand> Inputs => Value is { } value ? [value] : [];
}
public sealed record LirMissingReturn(SourceLocation Location) : LirTerminator(Location);
public sealed record LirSwitchFallthrough(SourceLocation Location) : LirTerminator(Location);
public sealed record LirUnreachable(SourceLocation Location) : LirTerminator(Location);

public sealed class LirBlock(int id)
{
    public int Id { get; } = id;
    // C# label assignment facts start at the switch input, even when a prior
    // guard ran. This constrains DA only; runtime effects and ownership persist.
    public int? SwitchInputBlock { get; internal set; }
    public List<LirInstruction> Instructions { get; } = [];
    public LirTerminator Terminator { get; internal set; } = null!;
}

public sealed record LirFunction(FunctionSymbol Symbol, IReadOnlyList<Slot> Slots, IReadOnlyList<LirBlock> Blocks);
public sealed record LirProgram(IReadOnlyList<LirFunction> Functions, FunctionSymbol? EntryPoint,
    IReadOnlyList<NamedTypeSymbol> Types)
{
    public IReadOnlyList<TypeSymbol> LayoutTypes => TypeClosure.Expand(Functions.SelectMany(f => f.Slots).Select(s => s.Type)
        .Concat(Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirSizeOf>().Select(size => size.OperandType))
        .Concat(Types.SelectMany(t => t.Fields).Select(f => f.Type)).Concat(Types));
}

internal sealed partial class Lowering(DiagnosticBag diagnostics)
{
    private readonly List<Slot> slots = [];
    private readonly Dictionary<int, Slot> variables = [];
    private readonly Dictionary<int, Place> references = [];
    private sealed record ViewValue(Slot Value, Place Source);
    private readonly Dictionary<int, ViewValue> views = [];
    private readonly List<LirBlock> blocks = [];
    private readonly Stack<(int Break, int? Continue, int ScopeDepth)> controls = [];
    private readonly Stack<(IReadOnlyList<LirBlock> Bodies, int ScopeDepth)> switchJumps = [];
    private readonly List<List<Slot>> scopes = [];
    private readonly List<Slot> expressionOwners = [];
    private readonly HashSet<HirNewArray> overwrittenArrays = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<HirStackAlloc> overwrittenStacks = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<HirIndex> boundsProvenIndexes = new(ReferenceEqualityComparer.Instance);
    private VariableSymbol? constructorReceiver;
    private int loan;
    private int reference;
    private LirBlock current = null!;

    public static LirProgram Lower(HirProgram program, DiagnosticBag diagnostics) =>
        new(program.Functions.Select(f => new Lowering(diagnostics).LowerFunction(f)).ToArray(), program.EntryPoint, program.Types);

    private LirFunction LowerFunction(HirFunction function)
    {
        constructorReceiver = function.Symbol.ConstructorReceiver;
        scopes.Add([]);
        foreach (var parameter in function.Symbol.Parameters)
        {
            var slot = AddVariable(parameter, isParameter: true);
            if (parameter.Type is NamedTypeSymbol { IsRefLike: true })
            {
                // The borrowed data is independent of the incoming aggregate's physical
                // header. Mutable Copy state must not gain write access to that data.
                var referents = new Slot(slots.Count, $"$referents{slot.Id}", TypeSymbol.Int, parameter.Location, IsBorrowReferentRoot: true);
                slots.Add(referents);
                views.Add(parameter.Id, new(slot, new(referents, [])));
            }
            else if (parameter.Type.IsBorrowedValue) views.Add(parameter.Id, new(slot, new(slot, [])));
        }
        current = NewBlock();
        LowerStatement(function.Body);
        EndScope(function.Symbol.Location);
        if (current.Terminator is null)
            current.Terminator = function.Symbol.ReturnType == TypeSymbol.Void
                ? new LirReturn(null, function.Symbol.Location) : new LirMissingReturn(function.Symbol.Location);
        // Earlier returns are lowered before roots in later branches are discovered.
        foreach (var block in blocks.Where(b => b.Terminator is LirReturn))
            foreach (var root in slots.Where(s => s.IsStackBuffer))
                if (!block.Instructions.OfType<LirStorageDead>().Any(dead => dead.Slot == root))
                    block.Instructions.Add(new LirStorageDead(root, function.Symbol.Location));
        return new(function.Symbol, slots, blocks);
    }

    private Slot AddVariable(VariableSymbol variable, bool isParameter = false)
    {
        var slot = new Slot(slots.Count, variable.Name, variable.Type, variable.Location, isParameter, variable.Mode,
            IsConstructingObject: variable == constructorReceiver && variable.Type is NamedTypeSymbol { IsStruct: false });
        slots.Add(slot);
        variables.Add(variable.Id, slot);
        scopes[^1].Add(slot);
        return slot;
    }

    private void EmitScopeExits(int remainingDepth, SourceLocation location)
    {
        for (var depth = scopes.Count - 1; depth >= remainingDepth; depth--)
            foreach (var slot in scopes[depth].AsEnumerable().Reverse())
                current.Instructions.Add(new LirStorageDead(slot, location));
    }

    private void EndScope(SourceLocation location)
    {
        if (current.Terminator is null) EmitScopeExits(scopes.Count - 1, location);
        scopes.RemoveAt(scopes.Count - 1);
    }

    private Slot Temporary(TypeSymbol type, SourceLocation location)
    {
        var slot = new Slot(slots.Count, $"$t{slots.Count}", type, location);
        slots.Add(slot);
        if (!type.IsCopy && type is not SpanTypeSymbol) expressionOwners.Add(slot);
        return slot;
    }

    private void Transfer(Slot target, Operand value, SourceLocation location) =>
        current.Instructions.Add(target.Type.IsCopy
            ? new LirCopy(target, value, location) : new LirMove(target, value, location));

    private void EndExpression(SourceLocation location, Slot? escaping = null)
    {
        foreach (var slot in expressionOwners.AsEnumerable().Reverse())
            if (slot != escaping) current.Instructions.Add(new LirDrop(slot, location));
        expressionOwners.Clear();
    }

    private Operand FullExpression(HirExpression expression, bool discard = false)
    {
        while (discard && expression is HirDiscardAssignment discarded) expression = discarded.Value;
        Operand value;
        if (discard && expression is HirTupleAssignment tuple)
        {
            LowerTupleAssignment(tuple, discard: true);
            value = new(TypeSymbol.Void, null, 0);
        }
        else if (discard && expression is HirAssign assignment)
        {
            LowerAssignment(assignment, discard: true);
            value = new(TypeSymbol.Void, null, 0);
        }
        else if (discard && expression is HirCoalesceAssign coalescing)
        {
            LowerCoalesceAssignment(coalescing);
            value = new(TypeSymbol.Void, null, 0);
        }
        else if (discard && expression is HirConditionalReference choice)
        {
            LowerConditionalReference(choice);
            value = new(TypeSymbol.Void, null, 0);
        }
        else if (discard && expression is HirCall { Function.ReturnMode: not ParameterMode.Value } call)
        {
            LowerReferenceCall(call);
            value = new(TypeSymbol.Void, null, 0);
        }
        else value = LowerExpression(expression);
        EndExpression(expression.Location);
        return value;
    }

    private LirBlock NewBlock()
    {
        var block = new LirBlock(blocks.Count);
        blocks.Add(block);
        return block;
    }

    private void Goto(LirBlock target, SourceLocation location)
    {
        current.Terminator ??= new LirGoto(target.Id, location);
    }

    private void LowerStatement(HirStatement statement)
    {
        if (current.Terminator is not null) return;
        switch (statement)
        {
            case HirBlock block:
                foreach (var proof in ArrayInitialization.Prove(block))
                {
                    if (proof.Allocation is HirNewArray array) overwrittenArrays.Add(array);
                    else overwrittenStacks.Add((HirStackAlloc)proof.Allocation);
                    boundsProvenIndexes.Add(proof.LoopIndex);
                }
                if (block.CreatesScope) scopes.Add([]);
                foreach (var child in block.Statements) LowerStatement(child);
                if (block.CreatesScope) EndScope(block.EndLocation ?? block.Location);
                break;
            case HirDeclare declaration:
                if (declaration.Variable.Type is NamedTypeSymbol { IsRefLike: true } && declaration.Initializer is null)
                {
                    // Constructor this is physical storage. Its referents are conservatively
                    // all borrowed inputs, independently of field assignment order or branches.
                    var sources = views.Values.SelectMany(v => v.Source.Sources)
                        .Concat(variables.Values.Where(slot => slot.IsParameter && slot.Mode is ParameterMode.In or ParameterMode.Ref)
                            .Select(slot => new Place(slot, []))).ToArray();
                    var receiver = AddVariable(declaration.Variable);
                    current.Instructions.Add(new LirStorageLive(receiver, statement.Location));
                    views.Add(declaration.Variable.Id, BorrowView(receiver, sources[0] with { Alternatives = sources },
                        declaration.Variable.Type, statement.Location));
                    break;
                }
                if (declaration.Variable.Type.IsBorrowedValue)
                {
                    var sourceView = LowerView(declaration.Initializer!);
                    var viewSlot = AddVariable(declaration.Variable);
                    current.Instructions.Add(new LirStorageLive(viewSlot, statement.Location));
                    current.Instructions.Add(new LirViewCopy(viewSlot, Operand.From(sourceView.Value), statement.Location));
                    views.Add(declaration.Variable.Id, BorrowView(viewSlot, ViewPlace(sourceView), declaration.Variable.Type, statement.Location));
                    EndExpression(statement.Location);
                    break;
                }
                if (declaration.Variable.Mode != ParameterMode.Value)
                {
                    var source = LowerPlace(((HirBorrowArgument)declaration.Initializer!).Value);
                    var localLoan = $"local{loan++}";
                    current.Instructions.Add(new LirBorrowStart(localLoan, source, statement.Location, declaration.Variable.Mode));
                    references.Add(declaration.Variable.Id, source with { ThroughLoan = localLoan });
                    EndExpression(statement.Location);
                    break;
                }
                var variable = AddVariable(declaration.Variable);
                current.Instructions.Add(new LirStorageLive(variable, statement.Location));
                if (variable.IsConstructingObject && declaration.Initializer is HirNewObject)
                    current.Instructions.Add(new LirAllocate(variable, (NamedTypeSymbol)variable.Type, statement.Location));
                else if (declaration.Initializer is not null)
                {
                    var initializer = LowerExpression(declaration.Initializer);
                    Transfer(variable, initializer, statement.Location);
                    EndExpression(statement.Location);
                }
                break;
            case HirExpressionStatement expression:
                FullExpression(expression.Expression, discard: true);
                break;
            case HirReturn ret:
                if (ret.Value?.Type.IsBorrowedValue == true)
                {
                    var returned = LowerView(ret.Value);
                    var returnSlot = Temporary(ret.Value.Type, ret.Location);
                    current.Instructions.Add(new LirViewCopy(returnSlot, Operand.From(returned.Value), ret.Location));
                    EndExpression(ret.Location);
                    EmitScopeExits(0, ret.Location);
                    current.Terminator = new LirReturn(Operand.From(returnSlot), ret.Location, ViewSource: returned.Source);
                    break;
                }
                if (ret.Mode != ParameterMode.Value)
                {
                    var place = LowerPlace(ret.Value!);
                    EndExpression(ret.Location);
                    EmitScopeExits(0, ret.Location);
                    current.Terminator = new LirReturn(null, ret.Location, place);
                    break;
                }
                var value = ret.Value is null ? (Operand?)null : LowerExpression(ret.Value);
                if (value is { Type.IsCopy: false } ownedReturn)
                    value = CopyToTemporary(ownedReturn, ret.Location);
                EndExpression(ret.Location, value?.Slot);
                EmitScopeExits(0, ret.Location);
                current.Terminator = new LirReturn(value, ret.Location);
                break;
            case HirIf branch:
                var thenBlock = NewBlock();
                var elseBlock = NewBlock();
                var join = NewBlock();
                LowerFullCondition(branch.Condition, thenBlock, elseBlock);
                current = thenBlock;
                LowerStatement(branch.Then);
                Goto(join, branch.Location);
                current = elseBlock;
                if (branch.Else is not null) LowerStatement(branch.Else);
                Goto(join, branch.Location);
                current = join;
                break;
            case HirSwitchStatement selection:
                LowerSwitchStatement(selection);
                break;
            case HirWhile loop:
                LowerLoop(null, loop.Condition, [], loop.Body, loop.Location);
                break;
            case HirDoWhile loop:
                LowerLoop(null, loop.Condition, [], loop.Body, loop.Location, testAfterBody: true);
                break;
            case HirFor loop:
                LowerLoop(loop.Initializer, loop.Condition, loop.Incrementors, loop.Body, loop.Location);
                break;
            case HirForEach loop:
                LowerForEach(loop);
                break;
            case HirBreak:
                EmitScopeExits(controls.Peek().ScopeDepth, statement.Location);
                current.Terminator = new LirGoto(controls.Peek().Break, statement.Location);
                break;
            case HirContinue:
                var loopTarget = controls.First(c => c.Continue is not null);
                EmitScopeExits(loopTarget.ScopeDepth, statement.Location);
                current.Terminator = new LirGoto(loopTarget.Continue!.Value, statement.Location);
                break;
            case HirGotoCase jump:
                var switchTarget = switchJumps.Peek();
                EmitScopeExits(switchTarget.ScopeDepth, jump.Location);
                current.Terminator = new LirGoto(switchTarget.Bodies[jump.Section].Id, jump.Location);
                break;
            case HirEmpty: break;
            default: throw new InvalidOperationException($"Unhandled HIR statement {statement.GetType().Name}.");
        }
    }

    private void LowerSwitchStatement(HirSwitchStatement selection)
    {
        var location = selection.Location;
        scopes.Add([]);
        Operand input;
        if (selection is { PreservesCopyReceiver: true, Variable: { } alias })
        {
            // A value local/parameter has stable Copy storage. Individual queries
            // borrow it only while testing, so guards and bodies may still use it.
            var source = LowerPlace(selection.Input);
            references.Add(alias.Id, source);
            input = Load(source, location);
        }
        else if (selection.Variable is { Type.IsBorrowedValue: true } viewVariable)
        {
            LowerPatternView(viewVariable, selection.Input);
            EndExpression(location);
            input = Operand.From(variables[viewVariable.Id]);
        }
        else if (selection.Variable is { } inputVariable)
        {
            var snapshot = AddVariable(inputVariable);
            current.Instructions.Add(new LirStorageLive(snapshot, location));
            Transfer(snapshot, LowerExpression(selection.Input), location);
            EndExpression(location);
            input = Operand.From(snapshot);
        }
        else if (selection.Input.Type is VariantTypeSymbol)
        {
            var value = LowerExpression(selection.Input);
            var snapshot = new Slot(slots.Count, $"$switch{slots.Count}", value.Type, location);
            slots.Add(snapshot);
            scopes[^1].Add(snapshot);
            current.Instructions.Add(new LirStorageLive(snapshot, location));
            Transfer(snapshot, value, location);
            EndExpression(location);
            input = Operand.From(snapshot);
        }
        else input = FullExpression(selection.Input);
        var inputBlock = current.Id;
        var dispatch = NewBlock();
        Goto(dispatch, location);
        current = dispatch;
        var after = NewBlock();
        var bodies = selection.Sections.Select(_ => NewBlock()).ToArray();
        var entries = selection.Sections.Select((section, index) => section.Locals.Count == 0 ? bodies[index] : NewBlock()).ToArray();
        var locals = new List<Slot>[bodies.Length];
        var fallback = Array.FindIndex(selection.Sections.ToArray(), s => s.IsDefault);
        var remaining = selection.Sections.Sum(section => section.Labels.Count);
        for (var i = 0; i < bodies.Length; i++)
        {
            scopes.Add([]);
            foreach (var variable in selection.Sections[i].Locals)
                current.Instructions.Add(new LirStorageLive(AddVariable(variable), variable.Location));
            locals[i] = scopes[^1];
            foreach (var label in selection.Sections[i].Labels)
            {
                current.SwitchInputBlock = inputBlock;
                var next = NewBlock();
                if (label.Test is not null)
                {
                    --remaining;
                    var matched = NewBlock();
                    LowerFullCondition(label.Test, matched, next);
                    if (remaining == 0 && selection.Exhaustive && fallback < 0)
                    {
                        current = next;
                        EmitScopeExits(0, location);
                        current.Terminator = new LirUnreachable(location);
                    }
                    current = matched;
                }
                else if (--remaining != 0 || !selection.Exhaustive || fallback >= 0)
                {
                    var matched = NewBlock();
                    if (input.Type is VariantTypeSymbol)
                        LowerVariantMembership(new(input.Slot!, []), label.VariantCases, matched, next, location);
                    else current.Terminator = new LirBranch(LowerScalarMembership(input, label.Matches, location), matched.Id, next.Id, location);
                    current = matched;
                }
                foreach (var binding in label.Bindings) Transfer(variables[binding.Id], input, binding.Location);
                foreach (var binding in label.VariantBindings)
                {
                    var variable = binding.GuardVariable ?? binding.Variable;
                    current.Instructions.Add(new LirVariantPeek(variables[variable.Id], new(input.Slot!, []), binding.Tag, variable.Location));
                }
                if (label.Guard is not null and not HirConstant { Value: not 0 })
                {
                    var accepted = NewBlock();
                    LowerFullCondition(label.Guard, accepted, next);
                    current = accepted;
                }
                foreach (var binding in label.VariantBindings.Where(binding => binding.GuardVariable is not null))
                {
                    var capture = variables[binding.Variable.Id];
                    if (binding.Tag == -1) Transfer(capture, input, location);
                    else current.Instructions.Add(new LirVariantUnwrap(capture, input, binding.Tag, location));
                }
                Goto(bodies[i], location);
                current = next;
            }
            EndScope(location);
        }
        current.SwitchInputBlock = inputBlock;
        Goto(fallback < 0 ? after : entries[fallback], location);
        controls.Push((after.Id, null, scopes.Count));
        switchJumps.Push((entries, scopes.Count));
        for (var i = 0; i < bodies.Length; i++)
        {
            if (entries[i] != bodies[i])
            {
                current = entries[i];
                foreach (var slot in locals[i]) current.Instructions.Add(new LirStorageLive(slot, slot.Location));
                Goto(bodies[i], location);
            }
            current = bodies[i];
            scopes.Add(locals[i]);
            LowerStatement(selection.Sections[i].Body);
            EndScope(location);
            current.Terminator ??= new LirSwitchFallthrough(selection.Sections[i].Body.Location);
        }
        controls.Pop();
        switchJumps.Pop();
        current = after;
        EndScope(location);
        if (selection.PreservesCopyReceiver) references.Remove(selection.Variable!.Id);
    }

    private void LowerLoop(HirStatement? initializer, HirExpression? condition,
        IReadOnlyList<HirExpression> incrementors, HirStatement body, SourceLocation location, bool testAfterBody = false)
    {
        scopes.Add([]);
        if (initializer is not null) LowerStatement(initializer);
        var test = NewBlock();
        var bodyBlock = NewBlock();
        var increment = NewBlock();
        var after = NewBlock();
        Goto(testAfterBody ? bodyBlock : test, location);
        current = test;
        if (condition is null) Goto(bodyBlock, location);
        else LowerFullCondition(condition, bodyBlock, after);
        controls.Push((after.Id, increment.Id, scopes.Count));
        current = bodyBlock;
        LowerStatement(body);
        Goto(increment, location);
        current = increment;
        foreach (var expression in incrementors) FullExpression(expression, discard: true);
        Goto(test, location);
        controls.Pop();
        current = after;
        EndScope(location);
    }

    private void LowerForEach(HirForEach loop)
    {
        if (loop.Source.Type is SpanTypeSymbol)
        {
            LowerBorrowedForEach(loop);
            return;
        }
        scopes.Add([]);
        var iterator = new Slot(slots.Count, $"$iter{slots.Count}", loop.Source.Type, loop.Location);
        slots.Add(iterator);
        scopes[^1].Add(iterator);
        current.Instructions.Add(new LirStorageLive(iterator, loop.Location));
        Transfer(iterator, LowerExpression(loop.Source), loop.Location);
        EndExpression(loop.Location);
        var test = NewBlock();
        var body = NewBlock();
        var after = NewBlock();
        Goto(test, loop.Location);
        current = test;
        var hasNext = Temporary(TypeSymbol.Bool, loop.Location);
        current.Instructions.Add(new LirIteratorHasNext(hasNext, new(iterator, []), loop.Location));
        current.Terminator = new LirBranch(Operand.From(hasNext), body.Id, after.Id, loop.Location);
        controls.Push((after.Id, test.Id, scopes.Count));
        current = body;
        scopes.Add([]);
        var element = AddVariable(loop.Variable);
        current.Instructions.Add(new LirStorageLive(element, loop.Location));
        current.Instructions.Add(new LirIteratorNext(element, new(iterator, []), loop.Location));
        LowerStatement(loop.Body);
        EndScope(loop.Location);
        Goto(test, loop.Location);
        controls.Pop();
        current = after;
        EndScope(loop.Location);
    }

    private void LowerBorrowedForEach(HirForEach loop)
    {
        scopes.Add([]);
        var source = LowerView(loop.Source);
        // A temporary owning root survives exactly the loop, including all early exits.
        var owner = source.Source.Canonical.Root;
        if (expressionOwners.Remove(owner)) scopes[^1].Add(owner);
        var snapshot = Temporary(loop.Source.Type, loop.Location);
        current.Instructions.Add(new LirViewCopy(snapshot, Operand.From(source.Value), loop.Location));
        var view = BorrowView(snapshot, ViewPlace(source), (SpanTypeSymbol)loop.Source.Type, loop.Location);
        EndExpression(loop.Location);
        var index = Temporary(TypeSymbol.Int, loop.Location);
        current.Instructions.Add(new LirCopy(index, Operand.Int(0), loop.Location));
        var test = NewBlock();
        var body = NewBlock();
        var increment = NewBlock();
        var after = NewBlock();
        Goto(test, loop.Location);
        current = test;
        current.Instructions.Add(new LirViewUse(view.Value, view.Source, loop.Location));
        var length = Temporary(TypeSymbol.Int, loop.Location);
        current.Instructions.Add(new LirArrayLength(length, ViewPlace(view), loop.Location));
        var predicate = Temporary(TypeSymbol.Bool, loop.Location);
        current.Instructions.Add(new LirBinary(predicate, Operand.From(index), BinaryOperator.Less, Operand.From(length), loop.Location));
        current.Terminator = new LirBranch(Operand.From(predicate), body.Id, after.Id, loop.Location);
        controls.Push((after.Id, increment.Id, scopes.Count));
        current = body;
        scopes.Add([]);
        var address = new ReferenceValue(reference++, loop.Variable.Type);
        var place = ViewPlace(view);
        // The private index starts at zero and advances only after index < snapshot.Length.
        // A successful step is at most int.MaxValue - 1, so its increment cannot wrap.
        current.Instructions.Add(new LirElementAddress(address, place, Operand.From(index), loop.Location, BoundsProven: true));
        place = place with { AddressReference = address, ReferenceDepth = 0, ElementDepth = 0 };
        if (loop.Variable.Mode == ParameterMode.Value)
        {
            var element = AddVariable(loop.Variable);
            current.Instructions.Add(new LirStorageLive(element, loop.Location));
            Transfer(element, Load(place, loop.Location), loop.Location);
        }
        else
        {
            var elementLoan = $"each{loan++}";
            current.Instructions.Add(new LirBorrowStart(elementLoan, place, loop.Location, loop.Variable.Mode));
            references.Add(loop.Variable.Id, place with { ThroughLoan = elementLoan });
        }
        LowerStatement(loop.Body);
        EndScope(loop.Location);
        Goto(increment, loop.Location);
        current = increment;
        current.Instructions.Add(new LirBinary(index, Operand.From(index), BinaryOperator.Add, Operand.Int(1), loop.Location));
        Goto(test, loop.Location);
        controls.Pop();
        current = after;
        EndScope(loop.Location);
    }

    private Operand LowerExpression(HirExpression expression)
    {
        if (expression.Type.IsBorrowedValue) return Operand.From(LowerView(expression).Value);
        switch (expression)
        {
            case HirDiscardAssignment discarded: return LowerExpression(discarded.Value);
            case HirConstant constant: return new(constant.Type, null, constant.Value);
            case HirSizeOf size:
                var sizeResult = Temporary(TypeSymbol.Int, size.Location);
                current.Instructions.Add(new LirSizeOf(sizeResult, size.OperandType, size.Location));
                return Operand.From(sizeResult);
            case HirCollection collection: return Operand.From(LowerCollectionBuffer(collection));
            case HirStringLiteral literal:
                var text = Temporary(TypeSymbol.String, literal.Location);
                current.Instructions.Add(new LirStringLiteral(text, literal.Utf8, literal.Location));
                return Operand.From(text);
            case HirStringInterpolation interpolation:
                return LowerStringAssembly(interpolation.Parts, interpolation.Location);
            case HirConsoleReadLine input:
                var lineResult = Temporary(input.Type, input.Location);
                current.Instructions.Add(new LirConsoleReadLine(lineResult, input.Location));
                return Operand.From(lineResult);
            case HirConsoleWrite output:
                current.Instructions.Add(new LirConsoleWrite(LowerBorrowPlace(output.Value), output.Location, output.IsError is null ? null : LowerExpression(output.IsError)));
                return new Operand(TypeSymbol.Void, null, 0);
            case HirStringFromUtf8 fromUtf8:
                var bytes = LowerExpression(fromUtf8.Bytes);
                var textResult = Temporary(fromUtf8.Type, fromUtf8.Location);
                current.Instructions.Add(new LirStringFromUtf8(textResult, bytes, fromUtf8.Validator, fromUtf8.Location));
                return Operand.From(textResult);
            case HirVariable variable:
                if (references.TryGetValue(variable.Variable.Id, out var reference)) return Load(reference, expression.Location);
                return CopyToTemporary(Operand.From(variables[variable.Variable.Id]), expression.Location);
            case HirField field:
                return Load(LowerPlace(field), expression.Location);
            case HirIndex index:
                return Load(LowerIndex(index), expression.Location);
            case HirArrayLength length:
                var arrayPlace = LowerBorrowPlace(length.Receiver);
                var arrayLength = Temporary(TypeSymbol.Int, expression.Location);
                current.Instructions.Add(new LirArrayLength(arrayLength, arrayPlace, expression.Location));
                return Operand.From(arrayLength);
            case HirNewList list:
                var capacity = LowerExpression(list.Capacity);
                var listValue = Temporary(list.Type, expression.Location);
                current.Instructions.Add(new LirNewList(listValue, capacity, expression.Location));
                // The fresh list has no source-level alias before initialization completes.
                foreach (var initializer in list.Initializers)
                {
                    var item = LowerExpression(initializer);
                    current.Instructions.Add(new LirListAdd(new(listValue, []), item, initializer.Location));
                }
                return Operand.From(listValue);
            case HirListCapacity capacityExpression:
                var listPlace = LowerBorrowPlace(capacityExpression.Receiver);
                var listCapacity = Temporary(TypeSymbol.Int, expression.Location);
                current.Instructions.Add(new LirListCapacity(listCapacity, listPlace, expression.Location));
                return Operand.From(listCapacity);
            case HirVariant:
                return LowerVariantChain(expression);
            case HirVariantTest test:
                var tested = LowerBorrowPlace(test.Receiver);
                var testResult = Temporary(TypeSymbol.Bool, test.Location);
                current.Instructions.Add(new LirVariantTest(testResult, tested, test.Tag, test.Location));
                return Operand.From(testResult);
            case HirVariantPeek peek:
                return Load(LowerVariantPeek(peek), peek.Location);
            case HirVariantUnwrap:
                return LowerVariantChain(expression);
            case HirIntoIterator iteration:
                var iteratedSource = LowerExpression(iteration.Receiver);
                var newIterator = Temporary(iteration.Type, iteration.Location);
                current.Instructions.Add(new LirIntoIterator(newIterator, iteratedSource, iteration.Location));
                return Operand.From(newIterator);
            case HirIndexOfAny search:
                var searchSource = LowerBorrowPlace(search.Receiver);
                // Keep the source loan live through needle evaluation. IndexOf reuses
                // the evaluated operand; it must not evaluate the expression twice.
                var firstNeedle = LowerExpression(search.First);
                var secondNeedle = search.Second is null ? firstNeedle : LowerExpression(search.Second);
                var thirdNeedle = search.Third is null ? (Operand?)null : LowerExpression(search.Third);
                var searchResult = Temporary(TypeSymbol.Int, search.Location);
                current.Instructions.Add(new LirIndexOfAny(searchResult, searchSource, firstNeedle, secondNeedle, search.Location, thirdNeedle, search.Equality, search.Second is null, search.Reverse));
                if (!search.ReturnsFound) return Operand.From(searchResult);
                var found = Temporary(TypeSymbol.Bool, search.Location);
                current.Instructions.Add(new LirBinary(found, Operand.From(searchResult), BinaryOperator.GreaterOrEqual, Operand.Int(0), search.Location));
                return Operand.From(found);
            case HirBinarySearch search: return LowerBinarySearch(search);
            case HirIndexOfAnyValues search:
                var valuesSource = LowerBorrowPlace(search.Receiver);
                var valuesNeedles = LowerBorrowPlace(search.Values);
                var valuesResult = Temporary(TypeSymbol.Int, search.Location);
                current.Instructions.Add(new LirIndexOfAnyValues(valuesResult, valuesSource, valuesNeedles, search.Location, search.Equality, search.Reverse));
                return Operand.From(valuesResult);
            case HirSequenceEqual equal:
                var equalLeft = LowerBorrowPlace(equal.Left);
                // Both sources remain live through right evaluation and the comparison.
                var equalRight = LowerBorrowPlace(equal.Right);
                var equalResult = Temporary(TypeSymbol.Bool, equal.Location);
                current.Instructions.Add(new LirSequenceEqual(equalResult, equalLeft, equalRight, equal.Location, equal.Equality));
                return Operand.From(equalResult);
            case HirSort sort: return LowerSort(sort);
            case HirSpanReverse reverse:
                var reversedView = LowerBorrowPlace(reverse.Receiver);
                current.Instructions.Add(new LirSpanReverse(reversedView, reverse.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirSpanFill { Receiver.Type: ArrayTypeSymbol } fill: return LowerArrayFill(fill);
            case HirSpanFill fill:
                var filledView = LowerBorrowPlace(fill.Receiver);
                // Keep the target loan alive through value evaluation; store only afterwards.
                var fillValue = LowerExpression(fill.Value);
                current.Instructions.Add(new LirSpanFill(filledView, fillValue, fill.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirSpanCopy copy:
                var copySource = LowerBorrowPlace(copy.Receiver);
                // The later use keeps its source loan alive while evaluating destination.
                var copyDestination = LowerBorrowPlace(copy.Target);
                var copyResult = copy.Try ? Temporary(TypeSymbol.Bool, copy.Location) : null;
                current.Instructions.Add(new LirSpanCopy(copyResult, copySource, copyDestination, copy.Location));
                return copyResult is null ? new(TypeSymbol.Void, null, 0) : Operand.From(copyResult);
            case HirSpanToArray copy:
                var copiedFrom = LowerBorrowPlace(copy.Receiver);
                var copiedArray = Temporary(copy.Type, copy.Location);
                current.Instructions.Add(new LirSpanToArray(copiedArray, copiedFrom, copy.Location));
                return Operand.From(copiedArray);
            case HirListSlice copy: return LowerListPatternSlice(copy);
            case HirIntoArray conversion:
                var convertedList = LowerExpression(conversion.Receiver);
                var convertedArray = Temporary(conversion.Type, conversion.Location);
                current.Instructions.Add(new LirIntoArray(convertedArray, convertedList, conversion.Location));
                return Operand.From(convertedArray);
            case HirListInsert insert:
                var insertList = LowerBorrowPlace(insert.Receiver);
                var insertLoan = $"insert{loan++}";
                current.Instructions.Add(new LirBorrowStart(insertLoan, insertList, insert.Location, ParameterMode.Ref, TwoPhase: true));
                var insertFirst = LowerExpression(insert.ItemFirst ? insert.Item : insert.Index);
                var insertSecond = LowerExpression(insert.ItemFirst ? insert.Index : insert.Item);
                current.Instructions.Add(new LirBorrowActivate(insertLoan, insert.Location));
                current.Instructions.Add(new LirListInsert(insertList with { ThroughLoan = insertLoan },
                    insert.ItemFirst ? insertSecond : insertFirst, insert.ItemFirst ? insertFirst : insertSecond, insert.Location));
                current.Instructions.Add(new LirBorrowEnd(insertLoan, insert.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListRemoveRange removeRange:
                var rangeList = LowerBorrowPlace(removeRange.Receiver);
                var rangeLoan = $"remove{loan++}";
                current.Instructions.Add(new LirBorrowStart(rangeLoan, rangeList, removeRange.Location, ParameterMode.Ref, TwoPhase: true));
                var rangeFirst = LowerExpression(removeRange.CountFirst ? removeRange.Count : removeRange.Index);
                var rangeSecond = LowerExpression(removeRange.CountFirst ? removeRange.Index : removeRange.Count);
                current.Instructions.Add(new LirBorrowActivate(rangeLoan, removeRange.Location));
                current.Instructions.Add(new LirListRemoveRange(rangeList with { ThroughLoan = rangeLoan },
                    removeRange.CountFirst ? rangeSecond : rangeFirst, removeRange.CountFirst ? rangeFirst : rangeSecond, removeRange.Location));
                current.Instructions.Add(new LirBorrowEnd(rangeLoan, removeRange.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListGetRange copy: return LowerListGetRange(copy);
            case HirListCopyTo copy: return LowerListCopyTo(copy);
            case HirArrayCopy copy: return LowerArrayCopy(copy);
            case HirArrayReverse reverse: return LowerArrayReverse(reverse);
            case HirSequenceForEach traversal: return LowerSequenceForEach(traversal);
            case HirListReverse reverse: return LowerListReverse(reverse);
            case HirListConvertAll conversion: return LowerListConvertAll(conversion);
            case HirListPredicateQuery query: return LowerListPredicateQuery(query);
            case HirListIndexSearch search: return LowerListIndexSearch(search);
            case HirListRemoveAll remove: return LowerListRemoveAll(remove);
            case HirListRemove remove: return LowerListRemove(remove);
            case HirListRemoveAt remove:
                var removedFrom = LowerBorrowPlace(remove.Receiver);
                var removeLoan = $"remove{loan++}";
                current.Instructions.Add(new LirBorrowStart(removeLoan, removedFrom, remove.Location, ParameterMode.Ref, TwoPhase: true));
                var removedIndex = LowerExpression(remove.Index);
                current.Instructions.Add(new LirBorrowActivate(removeLoan, remove.Location));
                current.Instructions.Add(new LirListRemoveAt(removedFrom with { ThroughLoan = removeLoan }, removedIndex, remove.Location));
                current.Instructions.Add(new LirBorrowEnd(removeLoan, remove.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListClear clear:
                var clearedList = LowerBorrowPlace(clear.Receiver);
                current.Instructions.Add(new LirListClear(clearedList, clear.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListEnsureCapacity reserve:
                var reservedList = LowerBorrowPlace(reserve.Receiver);
                var reserveLoan = $"reserve{loan++}";
                current.Instructions.Add(new LirBorrowStart(reserveLoan, reservedList, reserve.Location, ParameterMode.Ref, TwoPhase: true));
                var requestedCapacity = LowerExpression(reserve.Capacity);
                current.Instructions.Add(new LirBorrowActivate(reserveLoan, reserve.Location));
                var reservedCapacity = Temporary(TypeSymbol.Int, reserve.Location);
                current.Instructions.Add(new LirListEnsureCapacity(reservedCapacity, reservedList with { ThroughLoan = reserveLoan }, requestedCapacity, reserve.Location));
                current.Instructions.Add(new LirBorrowEnd(reserveLoan, reserve.Location));
                return Operand.From(reservedCapacity);
            case HirListSetCapacity setCapacity:
                var capacityTarget = LowerBorrowPlace(setCapacity.Receiver);
                var capacityValue = LowerExpression(setCapacity.Capacity);
                current.Instructions.Add(new LirListSetCapacity(capacityTarget, capacityValue, setCapacity.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListTrimExcess trim:
                current.Instructions.Add(new LirListTrimExcess(LowerBorrowPlace(trim.Receiver), trim.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirListAddRange add: return LowerListAddRange(add);
            case HirPatternListRange add: return LowerPatternListRange(add);
            case HirListInsertRange insert: return LowerListInsertRange(insert);
            case HirListAdd add:
                var addedTo = LowerBorrowPlace(add.Receiver);
                var addLoan = $"add{loan++}";
                current.Instructions.Add(new LirBorrowStart(addLoan, addedTo, add.Location, ParameterMode.Ref, TwoPhase: true));
                var added = LowerExpression(add.Value);
                current.Instructions.Add(new LirBorrowActivate(addLoan, add.Location));
                current.Instructions.Add(new LirListAdd(addedTo with { ThroughLoan = addLoan }, added, add.Location));
                current.Instructions.Add(new LirBorrowEnd(addLoan, add.Location));
                return new(TypeSymbol.Void, null, 0);
            case HirNewArray array:
                var count = LowerExpression(array.Length);
                var buffer = Temporary(array.Type, expression.Location);
                current.Instructions.Add(new LirNewArray(buffer, count, expression.Location, overwrittenArrays.Contains(array)));
                for (var i = 0; i < array.Initializers.Count; i++)
                {
                    var value = LowerExpression(array.Initializers[i]);
                    var element = new ReferenceValue(this.reference++, array.ArrayType.ElementType);
                    var source = new Place(buffer, []);
                    current.Instructions.Add(new LirElementAddress(element, source, Operand.Int(i), expression.Location));
                    current.Instructions.Add(new LirStore(source with { AddressReference = element, ElementDepth = 0 }, value, expression.Location, true));
                }
                return Operand.From(buffer);
            case HirDefault defaultValue:
                var zero = Temporary(defaultValue.Type, expression.Location);
                current.Instructions.Add(new LirDefault(zero, expression.Location));
                return Operand.From(zero);
            case HirNewStruct creation:
                var created = creation.Constructor is null ? Temporary(creation.Type, expression.Location)
                    : LowerExpression(creation.Constructor).Slot!;
                if (creation.Constructor is null) current.Instructions.Add(new LirDefault(created, expression.Location));
                var initializedFields = new HashSet<FieldSymbol>();
                foreach (var initializer in creation.Initializers)
                {
                    var value = LowerExpression(initializer.Value);
                    current.Instructions.Add(new LirStore(new Place(created, [initializer.Field]), value, initializer.Value.Location,
                        IsInitialization: creation.Constructor is null && initializedFields.Add(initializer.Field)));
                }
                return Operand.From(created);
            case HirTupleAssignment tuple:
                return LowerTupleAssignment(tuple);
            case HirDeconstruction deconstruction:
                return LowerDeconstruction(deconstruction);
            case HirTupleConvert tuple:
                scopes.Add([]);
                var tupleSnapshot = AddVariable(tuple.Snapshot);
                current.Instructions.Add(new LirStorageLive(tupleSnapshot, tuple.Location));
                Transfer(tupleSnapshot, LowerExpression(tuple.Input), tuple.Location);
                var tupleValue = LowerExpression(tuple.Result);
                EndScope(tuple.Location);
                return tupleValue;
            case HirNewObject creation:
                var allocated = creation.Constructor is null ? Temporary(creation.Type, expression.Location)
                    : LowerExpression(creation.Constructor).Slot!;
                if (creation.Constructor is null) current.Instructions.Add(new LirAllocate(allocated, creation.ObjectType, expression.Location));
                var initializedObjectFields = new HashSet<FieldSymbol>();
                foreach (var initializer in creation.Initializers)
                {
                    var value = LowerExpression(initializer.Value);
                    current.Instructions.Add(new LirStore(new Place(allocated, [initializer.Field]), value, initializer.Value.Location,
                        IsInitialization: creation.Constructor is null && initializedObjectFields.Add(initializer.Field)));
                }
                return Operand.From(allocated);
            case HirAssign assignment:
                return Load(LowerAssignment(assignment), expression.Location);
            case HirCoalesceAssign coalescing:
                var coalescedPlace = LowerCoalesceAssignment(coalescing);
                if (coalescing.Target is HirField { IsPropertySetTarget: true } && !coalescing.Type.IsCopy)
                    coalescedPlace = BorrowPropertyValue(coalescedPlace, coalescing.Location);
                var coalesced = Load(coalescedPlace, coalescing.Location);
                if (coalescing.Type == coalescing.Target.Type) return coalesced;
                var extracted = Temporary(coalescing.Type, coalescing.Location);
                current.Instructions.Add(new LirVariantUnwrap(extracted, coalesced, 1, coalescing.Location));
                return Operand.From(extracted);
            case HirConditionalAccess access:
                return LowerConditionalAccess(access);
            case HirTupleComparison comparison:
                return LowerTupleComparison(comparison);
            case HirLiftedOperation lifted:
                return LowerLiftedOperation(lifted);
            case HirNullableDefault nullableDefault:
                return LowerNullableDefault(nullableDefault);
            case HirNullableUpdate update:
                return LowerNullableUpdate(update);
            case HirIncrement increment:
                var incrementedPlace = LowerPlace(increment.Target);
                var old = Load(incrementedPlace, expression.Location);
                var incrementType = IntegerTypes.IsNarrow(IntegerTypes.Storage(increment.Type)) ? TypeSymbol.Int : IntegerTypes.Storage(increment.Type);
                var next = Temporary(incrementType, expression.Location);
                var promoted = ConvertInteger(old, incrementType, expression.Location);
                current.Instructions.Add(new LirBinary(next, promoted, increment.Delta > 0 ? BinaryOperator.Add : BinaryOperator.Subtract,
                    new(incrementType, null, NumericTypes.One(incrementType)), expression.Location) { IsChecked = increment.IsChecked });
                var incrementValue = ConvertInteger(Operand.From(next), increment.Type, expression.Location, increment.IsChecked);
                current.Instructions.Add(new LirStore(incrementedPlace, incrementValue, expression.Location));
                return increment.IsPostfix ? old : incrementValue;
            case HirUnary { Operator: UnaryOperator.Identity, Type: ArrayTypeSymbol } identity:
                return LowerExpression(identity.Operand) with { Type = identity.Type };
            case HirUnary unary:
                var operand = LowerExpression(unary.Operand);
                var unaryResult = Temporary(unary.Type, expression.Location);
                current.Instructions.Add(new LirUnary(unaryResult, unary.Operator, operand, expression.Location) { IsChecked = unary.IsChecked });
                return Operand.From(unaryResult);
            case HirBinary { Type: StringTypeSymbol } binary when StringConcatenation.Chain(binary) is { } chain:
                return LowerStringAssembly(chain, binary.Location);
            case HirBinary { Type: StringTypeSymbol } binary:
                var textLeft = LowerBorrowPlace(binary.Left);
                var leftLoan = $"concat{loan++}";
                current.Instructions.Add(new LirBorrowStart(leftLoan, textLeft, binary.Location));
                var textRight = LowerBorrowPlace(binary.Right);
                var rightLoan = $"concat{loan++}";
                current.Instructions.Add(new LirBorrowStart(rightLoan, textRight, binary.Location));
                var concatenated = Temporary(TypeSymbol.String, binary.Location);
                current.Instructions.Add(new LirStringConcat(concatenated,
                    textLeft with { ThroughLoan = leftLoan }, textRight with { ThroughLoan = rightLoan }, binary.Location));
                current.Instructions.Add(new LirBorrowEnd(rightLoan, binary.Location));
                current.Instructions.Add(new LirBorrowEnd(leftLoan, binary.Location));
                return Operand.From(concatenated);
            case HirBinary binary when binary.Operator is BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr:
                return HasPatternBindings(binary) ? LowerBoolean(binary) : LowerShortCircuit(binary);
            case HirBinary binary:
                var left = LowerExpression(binary.Left);
                var right = LowerExpression(binary.Right);
                var result = Temporary(binary.Type, expression.Location);
                current.Instructions.Add(new LirBinary(result, left, binary.Operator, right, expression.Location) { IsChecked = binary.IsChecked });
                return Operand.From(result);
            case HirObjectInitialization initialization:
                return LowerObjectInitialization(initialization);
            case HirDispose dispose:
                var disposed = CopyToTemporary(LowerExpression(dispose.Value), dispose.Location);
                current.Instructions.Add(new LirDrop(disposed.Slot!, dispose.Location));
                return new Operand(TypeSymbol.Void, null, 0);
            case HirPropertyUpdate update:
                return LowerPropertyUpdate(update);
            case HirPropertyWrite write:
                var setterArguments = LowerArguments(write.Call);
                var assigned = write.Type.IsCopy ? Temporary(write.Type, write.Location) : null;
                if (assigned is not null) Transfer(assigned, setterArguments[^1].Value!.Value, write.Location);
                current.Instructions.Add(new LirCall(null, write.Call.Function, setterArguments, write.Location));
                EndArguments(setterArguments, write.Location);
                return assigned is null ? new(TypeSymbol.Void, null, 0) : Operand.From(assigned);
            case HirCall call:
                if (call.Function.IsErasedPartial) return new(TypeSymbol.Void, null, 0);
                if (call.Function.ReturnMode != ParameterMode.Value) return Load(LowerReferenceCall(call), call.Location);
                Operand? callable = call.Callable is null ? null : LowerExpression(call.Callable);
                var arguments = LowerArguments(call);
                var target = call.Type == TypeSymbol.Void ? null : Temporary(call.Type, call.Location);
                current.Instructions.Add(new LirCall(target, call.Function, arguments, call.Location, Callable: callable));
                EndArguments(arguments, call.Location);
                return target is null ? new(TypeSymbol.Void, null, 0) : Operand.From(target);
            case HirFunctionAddress address:
                var functionPointer = Temporary(address.Type, address.Location);
                current.Instructions.Add(new LirFunctionAddress(functionPointer, address.Function, address.Location));
                return Operand.From(functionPointer);
            case HirVariantSwitch variantSelection:
                return LowerVariantSwitch(variantSelection);
            case HirIsPattern pattern:
                return LowerBoolean(pattern);
            case HirVariantIsPattern pattern:
                return LowerBoolean(pattern);
            case HirPatternQuery pattern:
                return LowerBoolean(pattern);
            case HirSwitch selection:
                return LowerSwitch(selection);
            case HirStringDiscriminant stringDiscriminant:
                return LowerStringDiscriminant(stringDiscriminant);
            case HirConditionalReference choice:
                return Load(LowerConditionalReference(choice), choice.Location);
            case HirConditional conditional:
                var whenTrue = NewBlock();
                var whenFalse = NewBlock();
                var join = NewBlock();
                var selected = Temporary(conditional.Type, conditional.Location);
                LowerCondition(conditional.Condition, whenTrue, whenFalse);
                current = whenTrue;
                var trueValue = LowerExpression(conditional.WhenTrue);
                Transfer(selected, trueValue, conditional.Location);
                Goto(join, conditional.Location);
                current = whenFalse;
                var falseValue = LowerExpression(conditional.WhenFalse);
                Transfer(selected, falseValue, conditional.Location);
                Goto(join, conditional.Location);
                current = join;
                return Operand.From(selected);
            default: throw new InvalidOperationException($"Unhandled HIR expression {expression.GetType().Name}.");
        }
    }

    private Operand LowerVariantChain(HirExpression expression)
    {
        // Evaluate the innermost payload first without one large lowering frame per wrapper.
        var chain = new List<HirExpression>();
        HirExpression? input = expression;
        while (input is HirVariant or HirVariantUnwrap)
        {
            chain.Add(input);
            input = input is HirVariant variant ? variant.Payload : ((HirVariantUnwrap)input).Receiver;
        }
        Operand? value = input is null ? null : LowerExpression(input);
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var item = chain[i];
            var result = Temporary(item.Type, item.Location);
            if (item is HirVariant variant)
                current.Instructions.Add(new LirVariant(result, variant.Tag, value, item.Location));
            else
                current.Instructions.Add(new LirVariantUnwrap(result, value!.Value, ((HirVariantUnwrap)item).Tag, item.Location));
            value = Operand.From(result);
        }
        return value!.Value;
    }

    private Operand LowerVariantSwitch(HirVariantSwitch selection, List<Place>? viewSources = null)
    {
        var location = selection.Location;
        scopes.Add([]);
        var input = LowerExpression(selection.Input);
        var snapshot = AddVariable(selection.Variable);
        current.Instructions.Add(new LirStorageLive(snapshot, location));
        Transfer(snapshot, input, location);
        var source = new Place(snapshot, []);
        var result = Temporary(selection.Type, location);
        var join = NewBlock();
        for (var i = 0; i < selection.Arms.Count; i++)
        {
            var arm = selection.Arms[i];
            var next = i + 1 < selection.Arms.Count ? NewBlock() : null;
            if (next is not null)
            {
                var matched = NewBlock();
                LowerVariantMembership(source, arm.Cases, matched, next, location);
                current = matched;
            }
            // Exhaustiveness makes the final pure tag/payload test redundant.
            scopes.Add([]);
            foreach (var local in arm.OutputLocals)
                current.Instructions.Add(new LirStorageLive(AddVariable(local), local.Location));
            foreach (var binding in arm.Bindings)
            {
                var variable = binding.GuardVariable ?? binding.Variable;
                var capture = AddVariable(variable);
                current.Instructions.Add(new LirStorageLive(capture, variable.Location));
                current.Instructions.Add(new LirVariantPeek(capture, source, binding.Tag, variable.Location));
            }
            if (arm.Guard is not null && next is not null)
            {
                var accepted = NewBlock();
                var rejected = NewBlock();
                LowerCondition(arm.Guard, accepted, rejected);
                current = rejected;
                EmitScopeExits(scopes.Count - 1, location);
                Goto(next, location);
                current = accepted;
            }
            foreach (var binding in arm.Bindings.Where(b => b.GuardVariable is not null))
            {
                var capture = AddVariable(binding.Variable);
                current.Instructions.Add(new LirStorageLive(capture, binding.Variable.Location));
                if (binding.Tag == -1) Transfer(capture, Operand.From(snapshot), location);
                else current.Instructions.Add(new LirVariantUnwrap(capture, Operand.From(snapshot), binding.Tag, location));
            }
            StoreSwitchResult(result, arm.Value, viewSources);
            EndScope(location);
            Goto(join, location);
            if (next is not null) current = next;
        }
        current = join;
        EndScope(location);
        return Operand.From(result);
    }

    private void LowerVariantMembership(Place source, IReadOnlyList<VariantPatternCase> cases,
        LirBlock matched, LirBlock next, SourceLocation location)
    {
        for (var index = 0; index < cases.Count; index++)
        {
            var item = cases[index];
            var failure = index + 1 < cases.Count ? NewBlock() : next;
            var active = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirVariantTest(active, source, item.Tag, location));
            var type = (VariantTypeSymbol)source.Type;
            var payloadType = item.Tag == 1 ? type.ValueType : type.ErrorType;
            var scalarType = payloadType is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : payloadType;
            if (item.Tag != 0 && (NumericTypes.IsNumeric(scalarType) || scalarType == TypeSymbol.Bool) &&
                !(item.Matches.Count == 1 && item.Matches[0] == ScalarPatterns.Domain(scalarType!)))
            {
                var inspect = NewBlock();
                current.Terminator = new LirBranch(Operand.From(active), inspect.Id, failure.Id, location);
                current = inspect;
                var payload = Temporary(payloadType!, location);
                current.Instructions.Add(new LirVariantPeek(payload, source, item.Tag, location));
                current.Terminator = new LirBranch(LowerScalarMembership(Operand.From(payload), item.Matches, location), matched.Id, failure.Id, location);
            }
            else current.Terminator = new LirBranch(Operand.From(active), matched.Id, failure.Id, location);
            current = failure;
        }
        if (cases.Count == 0) Goto(next, location);
    }

    private Operand LowerStringDiscriminant(HirStringDiscriminant text)
    {
        var location = text.Location;
        var source = LowerBorrowPlace(text.Input);
        var sourceLoan = $"match{loan++}";
        current.Instructions.Add(new LirBorrowStart(sourceLoan, source, location));
        var result = Temporary(TypeSymbol.Int, location);
        var join = NewBlock();
        for (var index = 0; index < text.Values.Count; index++)
        {
            var literal = LowerBorrowPlace(text.Values[index]);
            var literalLoan = $"match{loan++}";
            current.Instructions.Add(new LirBorrowStart(literalLoan, literal, location));
            var equal = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirCall(equal, text.Equal,
                [new(null, source, sourceLoan), new(null, literal, literalLoan)], location));
            current.Instructions.Add(new LirBorrowEnd(literalLoan, location));
            var matched = NewBlock();
            var next = NewBlock();
            current.Terminator = new LirBranch(Operand.From(equal), matched.Id, next.Id, location);
            current = matched;
            Transfer(result, new(TypeSymbol.Int, null, index + 1), location);
            Goto(join, location);
            current = next;
        }
        Transfer(result, new(TypeSymbol.Int, null, 0), location);
        Goto(join, location);
        current = join;
        current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        return Operand.From(result);
    }

    private Operand LowerSwitch(HirSwitch selection, List<Place>? viewSources = null)
    {
        if (selection.Arms.Any(arm => arm.Test is not null)) return LowerPositionalSwitch(selection, viewSources);
        var location = selection.Location;
        scopes.Add([]);
        var input = LowerExpression(selection.Input);
        var snapshot = AddVariable(selection.Variable);
        current.Instructions.Add(new LirStorageLive(snapshot, location));
        Transfer(snapshot, input, location);
        var result = Temporary(selection.Type, location);
        var join = NewBlock();
        for (var i = 0; i < selection.Arms.Count; i++)
        {
            var arm = selection.Arms[i];
            var next = i + 1 < selection.Arms.Count ? NewBlock() : null;
            // The binder proves exhaustive coverage. With no earlier match, the
            // last arm's pure pattern and absent/constant-true guard must match.
            if (next is not null)
            {
                var matched = NewBlock();
                current.Terminator = new LirBranch(LowerScalarMembership(Operand.From(snapshot), arm.Matches, location), matched.Id, next.Id, location);
                current = matched;
            }
            scopes.Add([]);
            foreach (var local in arm.OutputLocals)
                current.Instructions.Add(new LirStorageLive(AddVariable(local), local.Location));
            foreach (var binding in arm.Bindings)
            {
                var capture = AddVariable(binding);
                current.Instructions.Add(new LirStorageLive(capture, binding.Location));
                Transfer(capture, Operand.From(snapshot), binding.Location);
            }
            if (arm.Guard is not null && next is not null)
            {
                var accepted = NewBlock();
                var rejected = NewBlock();
                LowerCondition(arm.Guard, accepted, rejected);
                current = rejected;
                EmitScopeExits(scopes.Count - 1, location);
                Goto(next, location);
                current = accepted;
            }
            StoreSwitchResult(result, arm.Value, viewSources);
            EndScope(location);
            Goto(join, location);
            if (next is not null) current = next;
        }
        current = join;
        EndScope(location);
        return Operand.From(result);
    }

    private Operand LowerScalarMembership(Operand input, IReadOnlyList<ScalarPatternRange> ranges, SourceLocation location)
    {
        if (NumericTypes.IsFloating(input.Type)) return LowerFloatingMembership(input, ranges, location);
        if (IntegerTypes.IsNarrow(input.Type) || input.Type is EnumTypeSymbol)
            input = ConvertInteger(input, IntegerTypes.IsNarrow(IntegerTypes.Storage(input.Type)) ? TypeSymbol.Int : IntegerTypes.Storage(input.Type), location);
        var minimum = IntegerTypes.Minimum(input.Type);
        var maximum = IntegerTypes.Maximum(input.Type);
        Operand? union = null;
        foreach (var range in ranges)
        {
            var part = range.Min == minimum && range.Max == maximum ||
                input.Type == TypeSymbol.Bool && range.Min == 0 && range.Max == 1 ? Operand.Bool(true)
                : range.Min == range.Max ? Compare(BinaryOperator.Equal, range.Min)
                : range.Min == minimum ? Compare(BinaryOperator.LessOrEqual, range.Max)
                : range.Max == maximum ? Compare(BinaryOperator.GreaterOrEqual, range.Min)
                : Combine(Compare(BinaryOperator.GreaterOrEqual, range.Min), BinaryOperator.BitAnd,
                    Compare(BinaryOperator.LessOrEqual, range.Max));
            union = union is { } prior ? Combine(prior, BinaryOperator.BitOr, part) : part;
        }
        return union ?? Operand.Bool(false);

        Operand Compare(BinaryOperator op, Int128 bound)
        {
            var target = Temporary(TypeSymbol.Bool, location);
            var constant = new Operand(input.Type, null, IntegerTypes.Truncate(bound, input.Type));
            current.Instructions.Add(new LirBinary(target, input, op, constant, location));
            return Operand.From(target);
        }
        Operand Combine(Operand left, BinaryOperator op, Operand right)
        {
            var target = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(target, left, op, right, location));
            return Operand.From(target);
        }
    }

    private LirArgument[] LowerArguments(HirCall call)
    {
        var arguments = new LirArgument[call.Arguments.Count];
        for (var index = 0; index < arguments.Length; index++)
        {
            var position = call.ArgumentEvaluationOrder?[index] ?? index;
            arguments[position] = LowerArgument(call.Arguments[position]);
        }
        for (var i = 0; i < arguments.Length; i++)
            if ((arguments[i].StorageLoan ?? arguments[i].Loan) is { } id && (call.Function.Parameters[i].Mode is ParameterMode.Ref or ParameterMode.Out || call.Function.Parameters[i].Type is SpanTypeSymbol { ReadOnly: false }))
                current.Instructions.Add(new LirBorrowActivate(id, call.Location));
        return arguments;

        LirArgument LowerArgument(HirExpression a)
        {
            if (a.Type is NamedTypeSymbol { IsRefLike: true })
            {
                var aggregate = LowerView(a is HirBorrowArgument borrowedAggregate ? borrowedAggregate.Value : a);
                var referents = ViewPlace(aggregate);
                var id = $"call{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, referents, a.Location));
                if (a is HirBorrowArgument header)
                {
                    var storage = new Place(aggregate.Value, []);
                    var storageLoan = $"header{loan++}";
                    current.Instructions.Add(new LirBorrowStart(storageLoan, storage, a.Location, header.Mode,
                        TwoPhase: header.Mode == ParameterMode.Ref));
                    return new LirArgument(null, storage, id, referents, storageLoan);
                }
                // Later arguments may update scalar fields of constructor this.
                // A by-value input observes its value at its own evaluation point.
                var snapshot = Temporary(a.Type, a.Location);
                current.Instructions.Add(new LirViewCopy(snapshot, Operand.From(aggregate.Value), a.Location));
                return new LirArgument(Operand.From(snapshot), Loan: id, ViewSource: referents);
            }
            if (a.Type is SpanTypeSymbol span)
            {
                var view = LowerView(a);
                var place = ViewPlace(view);
                var id = $"call{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, place, a.Location,
                    span.ReadOnly ? ParameterMode.In : ParameterMode.Ref, TwoPhase: !span.ReadOnly));
                return new LirArgument(Operand.From(view.Value), Loan: id, ViewSource: place);
            }
            if (a is HirBorrowArgument borrowed)
            {
                var place = LowerBorrowPlace(borrowed.Value);
                var id = $"call{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, place, borrowed.Location, borrowed.Mode,
                    TwoPhase: borrowed.Mode is ParameterMode.Ref or ParameterMode.Out));
                return new LirArgument(null, place, id);
            }
            var argument = LowerExpression(a);
            return new LirArgument(a.Type.IsCopy ? argument : CopyToTemporary(argument, a.Location));
        }
    }

    private void EndArguments(IReadOnlyList<LirArgument> arguments, SourceLocation location)
    {
        foreach (var argument in arguments.Reverse())
        {
            if (argument.StorageLoan is { } storage) current.Instructions.Add(new LirBorrowEnd(storage, location));
            if (argument.Loan is { } id) current.Instructions.Add(new LirBorrowEnd(id, location));
        }
    }

    private static Place ViewPlace(ViewValue view) => new(view.Value, [], view.Source.ThroughLoan, Provenance: view.Source.Canonical);

    private ViewValue BorrowView(Slot value, Place source, TypeSymbol type, SourceLocation location)
    {
        var id = $"view{loan++}";
        current.Instructions.Add(new LirBorrowStart(id, source, location, type is SpanTypeSymbol { ReadOnly: false } ? ParameterMode.Ref : ParameterMode.In));
        return new(value, source.Canonical with { ThroughLoan = id });
    }

    private ViewValue LowerView(HirExpression expression)
    {
        switch (expression)
        {
            case HirLiftedOperation operation:
                return LowerSnapshots(operation.Snapshots, operation.Result, operation.Location, LowerView);
            case HirStaticView data:
                var staticView = Temporary(data.Type, data.Location);
                current.Instructions.Add(new LirStaticView(staticView, data.Data, data.Initializers.Count, data.Location));
                return BorrowView(staticView, StaticBorrowRoot(data.Location), data.Type, data.Location);
            case HirCollection collection:
                var buffer = LowerCollectionBuffer(collection);
                var collectionView = Temporary(collection.Type, collection.Location);
                var collectionSource = new Place(buffer, []);
                current.Instructions.Add(new LirNewView(collectionView, collectionSource, Operand.Int(0), null, collection.Location));
                return BorrowView(collectionView, collectionSource, collection.Type, collection.Location);
            case HirDiscardAssignment discarded:
                return LowerView(discarded.Value);
            case HirUnary { Operator: UnaryOperator.Identity } snapshot:
                return LowerView(snapshot.Operand);
            case HirNewStruct { Constructor: { } constructor }:
                return LowerView(constructor);
            case HirField field:
                var aggregate = LowerView(field.Receiver);
                var loaded = Load(new Place(aggregate.Value, [field.Field]), field.Location);
                return BorrowView(loaded.Slot!, aggregate.Source, field.Type, field.Location);
            case HirVariable variable:
                var view = views[variable.Variable.Id];
                current.Instructions.Add(new LirViewUse(view.Value, view.Source, expression.Location));
                return view;
            case HirStackAlloc stack:
                var stackLength = LowerExpression(stack.Length);
                // The storage survives nested scopes and full expressions until this method returns.
                // Entry initializes all roots, including those in branches that are never selected.
                var stackRoot = new Slot(slots.Count, $"$stack{slots.Count}", new ArrayTypeSymbol(stack.ViewType.ElementType),
                    stack.Location, IsStackBuffer: true);
                slots.Add(stackRoot);
                scopes[0].Add(stackRoot);
                current.Instructions.Add(new LirStackAlloc(stackRoot, stackLength, stack.Location,
                    stack.Initializers.Count != 0 || overwrittenStacks.Contains(stack)));
                for (var i = 0; i < stack.Initializers.Count; i++)
                {
                    var value = LowerExpression(stack.Initializers[i]);
                    var address = new ReferenceValue(reference++, stack.ViewType.ElementType);
                    var storage = new Place(stackRoot, []);
                    current.Instructions.Add(new LirElementAddress(address, storage, Operand.Int(i), stack.Location));
                    current.Instructions.Add(new LirStore(storage with { AddressReference = address, ElementDepth = 0 }, value, stack.Location, true));
                }
                var stackView = Temporary(stack.Type, stack.Location);
                var stackSource = new Place(stackRoot, []);
                current.Instructions.Add(new LirNewView(stackView, stackSource, Operand.Int(0), null, stack.Location));
                return BorrowView(stackView, stackSource, stack.Type, stack.Location);
            case HirEmptyView empty:
                var emptyValue = Temporary(empty.Type, empty.Location);
                current.Instructions.Add(new LirDefault(emptyValue, empty.Location));
                return BorrowView(emptyValue, StaticBorrowRoot(empty.Location), empty.Type, empty.Location);
            case HirRange range:
                var rangeSource = LowerBorrowPlace(range.Receiver);
                var rangeLoan = $"range{loan++}";
                current.Instructions.Add(new LirBorrowStart(rangeLoan, rangeSource, range.Location));
                var rangeStart = range.Start is null ? Operand.Int(0) : LowerExpression(range.Start);
                if (range.Receiver.Type is ArrayTypeSymbol && range.Start is not null && !range.StartEncoded)
                    current.Instructions.Add(new LirRangeEndpoint(rangeStart, range.Start.Location));
                var last = range.End is null ? (Operand?)null : LowerExpression(range.End);
                if (range.Receiver.Type is ArrayTypeSymbol && last is { } endpoint && !range.EndEncoded)
                    current.Instructions.Add(new LirRangeEndpoint(endpoint, range.End!.Location));
                if (range.RangeValue is { } argument)
                {
                    var value = LowerExpression(argument);
                    var type = (NamedTypeSymbol)argument.Type;
                    var encodedField = ((NamedTypeSymbol)type.Fields[0].Type).Fields[0];
                    rangeStart = Load(new Place(value.Slot!, [type.Fields[0], encodedField]), range.Location);
                    last = Load(new Place(value.Slot!, [type.Fields[1], encodedField]), range.Location);
                }
                var count = SequenceLength(rangeSource with { ThroughLoan = rangeLoan }, range.Location);
                if (range.StartFromEnd) rangeStart = Subtract(count, rangeStart, range.Location);
                if (range.StartEncoded || range.RangeValue is not null) rangeStart = IndexOffset(rangeStart, count, range.Location);
                var end = last is null ? count : range.EndFromEnd ? Subtract(count, last.Value, range.Location) : last.Value;
                if (range.EndEncoded || range.RangeValue is not null) end = IndexOffset(end, count, range.Location);
                var rangeValue = Temporary(range.Type, range.Location);
                current.Instructions.Add(new LirNewView(rangeValue, rangeSource with { ThroughLoan = rangeLoan }, rangeStart,
                    Subtract(end, rangeStart, range.Location), range.Location));
                current.Instructions.Add(new LirBorrowEnd(rangeLoan, range.Location));
                return BorrowView(rangeValue, rangeSource, range.Type, range.Location);
            case HirView slice:
                var source = LowerBorrowPlace(slice.Receiver);
                var reservation = $"slice{loan++}";
                current.Instructions.Add(new LirBorrowStart(reservation, source, slice.Location));
                var length = slice.LengthFirst ? LowerExpression(slice.Length!) : (Operand?)null;
                var start = slice.Start is null ? Operand.Int(0) : LowerExpression(slice.Start);
                if (!slice.LengthFirst && slice.Length is not null) length = LowerExpression(slice.Length);
                var target = Temporary(slice.Type, slice.Location);
                current.Instructions.Add(new LirNewView(target, source with { ThroughLoan = reservation }, start, length, slice.Location));
                current.Instructions.Add(new LirBorrowEnd(reservation, slice.Location));
                return BorrowView(target, source, slice.ViewType, slice.Location);
            case HirCall call:
                Operand? callable = call.Callable is null ? null : LowerExpression(call.Callable);
                var arguments = LowerArguments(call);
                var result = Temporary(call.Type, call.Location);
                current.Instructions.Add(new LirCall(result, call.Function, arguments, call.Location, Callable: callable));
                EndArguments(arguments, call.Location);
                var origin = ReturnedSources(call, arguments);
                return BorrowView(result, origin, call.Type, call.Location);
            case HirConditional choice:
                var whenTrue = NewBlock();
                var whenFalse = NewBlock();
                var join = NewBlock();
                var selected = Temporary(choice.Type, choice.Location);
                LowerCondition(choice.Condition, whenTrue, whenFalse);
                var first = Branch(whenTrue, choice.WhenTrue);
                var second = Branch(whenFalse, choice.WhenFalse);
                var sources = ConditionalSources([first.Source, second.Source], whenTrue.Id);
                current = join;
                return BorrowView(selected, first.Source with { ThroughLoan = null, Alternatives = sources },
                    choice.Type, choice.Location);

                ViewValue Branch(LirBlock block, HirExpression expression)
                {
                    current = block;
                    var value = LowerView(expression);
                    current.Instructions.Add(new LirViewCopy(selected, Operand.From(value.Value), expression.Location));
                    Goto(join, choice.Location);
                    return value;
                }
            case HirSwitch or HirVariantSwitch:
                return LowerSwitchView(expression);
            default: throw new InvalidOperationException("没有已验证来源的视图表达式。");
        }
    }

    private Place LowerReferenceCall(HirCall call)
    {
        Operand? callable = call.Callable is null ? null : LowerExpression(call.Callable);
        var arguments = LowerArguments(call);
        var result = new ReferenceValue(reference++, call.Type);
        current.Instructions.Add(new LirCall(null, call.Function, arguments, call.Location, result, callable));
        EndArguments(arguments, call.Location);
        var source = ReturnedSources(call, arguments);
        // The pointer comes from the actual call; the canonical path is only its checked provenance.
        source = source with { AddressReference = result, ReferenceDepth = source.Fields.Count,
            // A declared interface source protects its entire anchor; it does not
            // identify which field the actual returned pointer addresses.
            ElementDepth = call.Function.BorrowReturnSources.Any(s => s.IsWholeSource) ? source.Fields.Count : source.ElementDepth };
        var resultLoan = $"return{loan++}";
        current.Instructions.Add(new LirBorrowStart(resultLoan, source, call.Location, call.Function.ReturnMode));
        return source with { ThroughLoan = resultLoan };
    }

    private Place StaticBorrowRoot(SourceLocation location)
    {
        // An immortal, compile-time-only permission root. Never address or emit this slot.
        var root = new Slot(slots.Count, $"$empty{slots.Count}", TypeSymbol.Int, location, IsStaticBorrowRoot: true);
        slots.Add(root);
        return new(root, []);
    }

    private Operand IndexOffset(Operand encoded, Operand length, SourceLocation location)
    {
        Operand Int(Operand left, BinaryOperator operation, Operand right)
        {
            var result = Temporary(TypeSymbol.Int, location);
            current.Instructions.Add(new LirBinary(result, left, operation, right, location));
            return Operand.From(result);
        }
        // A negative encoding ~n maps to length-n. Arithmetic is deliberately unchecked.
        var sign = Int(encoded, BinaryOperator.ShiftRight, Operand.Int(31));
        var adjustment = Int(Int(length, BinaryOperator.Add, Operand.Int(1)), BinaryOperator.BitAnd, sign);
        return Int(encoded, BinaryOperator.Add, adjustment);
    }

    private Operand SequenceLength(Place source, SourceLocation location)
    {
        var result = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirArrayLength(result, source, location));
        return Operand.From(result);
    }

    private Operand Subtract(Operand left, Operand right, SourceLocation location)
    {
        var result = Temporary(TypeSymbol.Int, location);
        current.Instructions.Add(new LirBinary(result, left, BinaryOperator.Subtract, right, location));
        return Operand.From(result);
    }

    private Place ReturnedSources(HirCall call, IReadOnlyList<LirArgument> arguments)
    {
        var origins = call.Function.BorrowReturnSources.Select(contract =>
        {
            if (contract.IsStatic) return StaticBorrowRoot(call.Location);
            var origin = arguments[contract.ParameterIndex].ViewSource ?? arguments[contract.ParameterIndex].Reference!;
            foreach (var field in contract.Fields) origin = origin.Field(field);
            return origin;
        }).ToArray();
        var sources = origins.SelectMany(p => p.Sources)
            .DistinctBy(p => (p.Root.Id, string.Join('.', p.Fields.Select(f => f.Index)), p.ThroughLoan, p.HasElementSource)).ToArray();
        // Keep element/address metadata from the actual input. Only provenance is joined.
        return sources.Length == 1 ? origins[0] : origins[0] with { ThroughLoan = null, Alternatives = sources };
    }

    private Place LowerConditionalReference(HirConditionalReference choice)
    {
        var whenTrue = NewBlock();
        var whenFalse = NewBlock();
        var join = NewBlock();
        LowerCondition(choice.Condition, whenTrue, whenFalse);
        var first = Branch(whenTrue, choice.WhenTrue);
        var second = Branch(whenFalse, choice.WhenFalse);
        var sources = ConditionalSources([first.Place, second.Place], whenTrue.Id);
        current = join;
        var pointer = new ReferenceValue(reference++, choice.Type);
        current.Instructions.Add(new LirReferencePhi(pointer, first.Pointer, first.Block, second.Pointer, second.Block, choice.Location));
        var selected = first.Place with { AddressReference = pointer, ReferenceDepth = first.Place.Fields.Count,
            ThroughLoan = null, Alternatives = sources };
        if (choice.ReadOnly)
        {
            var readonlyLoan = $"choice{loan++}";
            current.Instructions.Add(new LirBorrowStart(readonlyLoan, selected, choice.Location));
            selected = selected with { ThroughLoan = readonlyLoan };
        }
        return selected;

        (Place Place, ReferenceValue Pointer, int Block) Branch(LirBlock block, HirExpression expression)
        {
            current = block;
            var place = LowerPlace(expression);
            // Address emission contains no internal branches. Explicit exits keep phi predecessors
            // correct even when evaluating a branch performed bounds checks or constructed objects.
            var exit = NewBlock();
            Goto(exit, choice.Location);
            current = exit;
            var addressLoan = $"address{loan++}";
            current.Instructions.Add(new LirBorrowStart(addressLoan, place, expression.Location, AddressOnly: true));
            var address = new ReferenceValue(reference++, choice.Type);
            current.Instructions.Add(new LirPlaceAddress(address, place, expression.Location));
            current.Instructions.Add(new LirBorrowEnd(addressLoan, expression.Location));
            Goto(join, choice.Location);
            return (place, address, exit.Id);
        }

    }

    private Place[] ConditionalSources(IEnumerable<Place> choices, int firstBlock)
    {
        var branchLoans = blocks.Skip(firstBlock).SelectMany(b => b.Instructions)
            .OfType<LirBorrowStart>().ToDictionary(b => b.Loan);
        return choices.SelectMany(choice => choice.Sources).SelectMany(ExternalSources)
            .DistinctBy(p => (p.Root.Id, string.Join('.', p.Fields.Select(f => f.Index)), p.ThroughLoan, p.HasElementSource)).ToArray();

        IEnumerable<Place> ExternalSources(Place source)
        {
            if (source.ThroughLoan is { } parent && branchLoans.TryGetValue(parent, out var declaration))
            {
                // Branch-local call loans are not active on both incoming paths. Preserve their
                // external parents and owner paths instead; the selected address remains the phi.
                var parents = declaration.Source.Sources.Where(p => p.Root == source.Root &&
                    p.Fields.SequenceEqual(source.Fields.Take(p.Fields.Count))).ToArray();
                if (parents.Length == 0) throw new InvalidOperationException("条件借用不能丢失分支来源。");
                foreach (var candidate in parents)
                    foreach (var external in ExternalSources(source with { ThroughLoan = candidate.ThroughLoan })) yield return external;
            }
            else yield return source;
        }
    }

    private Place LowerAssignment(HirAssign assignment, bool discard = false)
    {
        var target = LowerPlace(assignment.Target);
        if (assignment.Type == TypeSymbol.String && assignment.CompoundOperator == BinaryOperator.Add)
        {
            var appendLoan = $"append{loan++}";
            current.Instructions.Add(new LirBorrowStart(appendLoan, target, assignment.Location, ParameterMode.Ref, TwoPhase: true));
            var suffix = LowerBorrowPlace(assignment.Value);
            var suffixLoan = $"append{loan++}";
            current.Instructions.Add(new LirBorrowStart(suffixLoan, suffix, assignment.Location));
            var snapshot = new StringSnapshot(reference++);
            current.Instructions.Add(new LirStringSnapshot(snapshot, suffix with { ThroughLoan = suffixLoan }, assignment.Location));
            current.Instructions.Add(new LirBorrowEnd(suffixLoan, assignment.Location));
            // No user code or owner drop can run between the snapshot and append.
            // The append helper retargets an owning self-source after a possible realloc.
            current.Instructions.Add(new LirBorrowActivate(appendLoan, assignment.Location));
            current.Instructions.Add(new LirStringAppend(target with { ThroughLoan = appendLoan }, snapshot, assignment.Location));
            current.Instructions.Add(new LirBorrowEnd(appendLoan, assignment.Location));
            return assignment.Target is HirField { IsPropertySetTarget: true } && !assignment.Type.IsCopy
                ? BorrowPropertyValue(target, assignment.Location) : target;
        }
        string? reservation = null;
        if (target.Sources.Any(p => p.HasElementSource || p.Fields.Count != 0 && !p.Root.Type.IsCopy))
        {
            reservation = $"assign{loan++}";
            current.Instructions.Add(new LirBorrowStart(reservation, target, assignment.Location, AddressOnly: !target.HasElementSource));
        }
        var previous = assignment.CompoundOperator is null ? (Operand?)null :
            target.Fields.Count == 0 && target.ThroughLoan is null && target.ElementDepth is null && target.AddressReference is null
                ? CopyToTemporary(Operand.From(target.Root), assignment.Location) : Load(target, assignment.Location);
        Operand? postfix = assignment.IsPostfix && !discard && assignment.Type.IsCopy ? Load(target, assignment.Location) : null;
        if (assignment.Previous is { } input) references.Add(input.Id, target);
        var value = LowerExpression(assignment.Value);
        if (assignment.Previous is { } saved) references.Remove(saved.Id);
        if (assignment.IsPostfix && !discard && !assignment.Type.IsCopy) postfix = Load(target, assignment.Location);
        if (assignment.CompoundOperator is { } op)
        {
            var arithmeticType = IntegerTypes.IsNarrow(IntegerTypes.Storage(target.Type)) ? TypeSymbol.Int : IntegerTypes.Storage(target.Type);
            var combined = Temporary(arithmeticType, assignment.Location);
            var promoted = ConvertInteger(previous!.Value, arithmeticType, assignment.Location);
            current.Instructions.Add(new LirBinary(combined, promoted, op, value, assignment.Location) { IsChecked = assignment.IsChecked });
            value = ConvertInteger(Operand.From(combined), target.Type, assignment.Location, assignment.IsChecked);
        }
        if (reservation is not null) current.Instructions.Add(new LirBorrowEnd(reservation, assignment.Location));
        if (target.Fields.Count == 0 && target.ElementDepth is null && !target.Type.IsCopy && target.ThroughLoan is null && target.AddressReference is null) Transfer(target.Root, value, assignment.Location);
        else current.Instructions.Add(new LirStore(target, value, assignment.Location));
        if (postfix is { } old) return new(old.Slot!, []);
        return assignment.Target is HirField { IsPropertySetTarget: true } && !assignment.Type.IsCopy
            ? BorrowPropertyValue(target, assignment.Location) : target;
    }

    private Place LowerIndex(HirIndex index)
    {
        var source = LowerBorrowPlace(index.Receiver);
        var reservation = $"index{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, source, index.Location));
        var offset = LowerExpression(index.Index);
        if (index.FromEnd) offset = Subtract(SequenceLength(source with { ThroughLoan = reservation }, index.Location), offset, index.Location);
        if (index.EncodedIndex) offset = IndexOffset(offset, SequenceLength(source with { ThroughLoan = reservation }, index.Location), index.Location);
        var address = new ReferenceValue(reference++, index.Type);
        current.Instructions.Add(new LirElementAddress(address, source with { ThroughLoan = reservation }, offset, index.Location,
            BoundsProven: boundsProvenIndexes.Contains(index)));
        current.Instructions.Add(new LirBorrowEnd(reservation, index.Location));
        // A nested element address still belongs to the original containing sequence.
        return source with { AddressReference = address, ReferenceDepth = source.Fields.Count, ElementDepth = source.Fields.Count,
            Provenance = source.HasElementSource ? source.Canonical : source.Provenance };
    }

    private Place DiscardPlace(HirVariable variable)
    {
        var slot = Temporary(variable.Type, variable.Location);
        current.Instructions.Add(new LirStorageLive(slot, variable.Location));
        return new(slot, []);
    }

    private Place LowerPlace(HirExpression expression) => expression switch
    {
        HirVariable { Variable.IsDiscard: true } variable => DiscardPlace(variable),
        HirVariable { Type: NamedTypeSymbol { IsRefLike: true } } variable => new(LowerView(variable).Value, []),
        HirVariable variable => references.TryGetValue(variable.Variable.Id, out var reference)
            ? reference : new(variables[variable.Variable.Id], []),
        HirField field => LowerFieldPlace(field),
        HirVariantPeek peek => LowerVariantPeek(peek),
        HirIndex index => LowerIndex(index),
        HirConditionalReference choice => LowerConditionalReference(choice),
        HirCall { Function.ReturnMode: not ParameterMode.Value } call => LowerReferenceCall(call),
        HirAssign { Type.IsCopy: false } assignment => LowerAssignment(assignment),
        HirCoalesceAssign { Type.IsCopy: false } assignment => LowerCoalesceResultPlace(assignment),
        _ => new(LowerExpression(expression).Slot ?? throw new InvalidOperationException("需要值的临时位置。"), [])
    };

    private Place LowerFieldPlace(HirField field)
    {
        if (field.IsConstructorTarget && field.Receiver is HirVariable { Type: NamedTypeSymbol { IsRefLike: true } } receiver)
            return new Place(variables[receiver.Variable.Id], [field.Field]);
        var place = LowerPlace(field.Receiver).Field(field.Field);
        if (field.IsConstructorTarget || field.IsPropertySetTarget || !field.Field.IsAutoProperty && !field.Field.IsReadOnly || field.Type.IsCopy) return place;
        return BorrowPropertyValue(place, field.Location);
    }

    private Place BorrowPropertyValue(Place place, SourceLocation location)
    {
        var id = $"property{loan++}";
        current.Instructions.Add(new LirBorrowStart(id, place, location));
        return place with { ThroughLoan = id };
    }

    private Place LowerBorrowPlace(HirExpression expression)
    {
        if (expression is HirUnary { Operator: UnaryOperator.Identity, Type: ArrayTypeSymbol } identity)
            return LowerBorrowPlace(identity.Operand);
        if (expression.Type is SpanTypeSymbol) return ViewPlace(LowerView(expression));
        if (expression is HirVariable or HirField or HirIndex or HirVariantPeek or HirConditionalReference or HirAssign { Type.IsCopy: false } or HirCoalesceAssign { Type.IsCopy: false } or HirCall { Function.ReturnMode: not ParameterMode.Value }) return LowerPlace(expression);
        var value = LowerExpression(expression);
        return new(value.Slot ?? CopyToTemporary(value, expression.Location).Slot!, []);
    }

    private Operand Load(Place source, SourceLocation location)
    {
        var target = Temporary(source.Type, location);
        current.Instructions.Add(new LirLoad(target, source, location));
        return Operand.From(target);
    }

    private Operand CopyToTemporary(Operand value, SourceLocation location)
    {
        var target = Temporary(value.Type, location);
        Transfer(target, value, location);
        return Operand.From(target);
    }

    private Operand ConvertInteger(Operand value, TypeSymbol type, SourceLocation location, bool checkOverflow = false)
    {
        if (value.Type == type) return value;
        if (NumericTypes.IsFloating(value.Type) || NumericTypes.IsFloating(type))
        {
            var converted = Temporary(type, location);
            current.Instructions.Add(new LirUnary(converted, UnaryOperator.FloatConvert, value, location) { IsChecked = checkOverflow });
            return Operand.From(converted);
        }
        if (value.Type is EnumTypeSymbol source)
        {
            var scalar = Temporary(source.UnderlyingType, location);
            current.Instructions.Add(new LirUnary(scalar, UnaryOperator.Identity, value, location));
            value = Operand.From(scalar);
        }
        if (type is EnumTypeSymbol target)
        {
            value = ConvertInteger(value, target.UnderlyingType, location, checkOverflow);
            var nominal = Temporary(target, location);
            current.Instructions.Add(new LirUnary(nominal, UnaryOperator.Identity, value, location));
            return Operand.From(nominal);
        }
        if (value.Type == type) return value;
        if (IntegerTypes.IsNarrow(value.Type))
        {
            var widened = Temporary(TypeSymbol.Int, location);
            current.Instructions.Add(new LirUnary(widened, IntegerTypes.Widen(value.Type), value, location));
            value = Operand.From(widened);
            if (type == TypeSymbol.Int) return value;
        }
        var op = IntegerTypes.Is64(type) ? IntegerTypes.IsUnsigned(type) ? UnaryOperator.ToUInt64 : UnaryOperator.ToInt64 : type == TypeSymbol.UInt ? UnaryOperator.ToUInt32
            : type == TypeSymbol.Int ? UnaryOperator.ToInt32 : IntegerTypes.Narrow(type);
        var result = Temporary(type, location);
        current.Instructions.Add(new LirUnary(result, op, value, location) { IsChecked = checkOverflow });
        return Operand.From(result);
    }

    private Operand LowerStringAssembly(IReadOnlyList<HirExpression> sourceParts, SourceLocation location)
    {
        var parts = new List<StringInterpolationPart>();
        var textLoans = new List<string>();
        foreach (var part in sourceParts)
        {
            if (part.Type == TypeSymbol.String)
            {
                var place = LowerBorrowPlace(part);
                var partLoan = $"format{loan++}";
                current.Instructions.Add(new LirBorrowStart(partLoan, place, part.Location));
                parts.Add(new(place with { ThroughLoan = partLoan }, null));
                textLoans.Add(partLoan);
            }
            else parts.Add(new(null, LowerExpression(part)));
        }
        var formatted = Temporary(TypeSymbol.String, location);
        current.Instructions.Add(new LirStringInterpolation(formatted, parts, location));
        foreach (var partLoan in textLoans.AsEnumerable().Reverse())
            current.Instructions.Add(new LirBorrowEnd(partLoan, location));
        return Operand.From(formatted);
    }

    private Operand LowerShortCircuit(HirBinary binary)
    {
        var left = LowerExpression(binary.Left);
        var right = NewBlock();
        var shortCircuit = NewBlock();
        var join = NewBlock();
        var result = Temporary(TypeSymbol.Bool, binary.Location);
        var isAnd = binary.Operator == BinaryOperator.LogicalAnd;
        current.Terminator = new LirBranch(left, isAnd ? right.Id : shortCircuit.Id,
            isAnd ? shortCircuit.Id : right.Id, binary.Location);
        current = shortCircuit;
        current.Instructions.Add(new LirCopy(result, Operand.Bool(!isAnd), binary.Location));
        Goto(join, binary.Location);
        current = right;
        var rightValue = LowerExpression(binary.Right);
        current.Instructions.Add(new LirCopy(result, rightValue, binary.Location));
        Goto(join, binary.Location);
        current = join;
        return Operand.From(result);
    }
}
