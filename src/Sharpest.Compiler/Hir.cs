namespace Sharpest.Compiler;

public enum UnaryOperator { Identity, Negate, Not, Complement, WidenByte, NarrowByte, WidenChar, NarrowChar, WidenSByte, NarrowSByte, WidenShort, NarrowShort, WidenUShort, NarrowUShort, ToUInt32, ToInt32, ToInt64, ToUInt64, FloatConvert, FloatIsNaN, FloatIsFinite, FloatIsInfinity, FloatHash, FloatIsNegative, FloatAbs, FloatSign, FloatSqrt, FloatFloor, FloatCeiling, FloatTruncate, FloatRound, FloatBitIncrement, FloatBitDecrement, BitCast, PopCount, LeadingZeroCount, TrailingZeroCount, PanicIfTrue }
public enum BinaryOperator
{
    Add, Subtract, Multiply, Divide, Remainder, ShiftLeft, ShiftRight,
    BitAnd, BitOr, BitXor, Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual,
    LogicalAnd, LogicalOr, UnsignedShiftRight, RotateLeft, RotateRight
}

public enum ParameterMode { Value, In, Ref, Out }
public sealed record VariableSymbol(int Id, string Name, TypeSymbol Type, SourceLocation Location,
    ParameterMode Mode = ParameterMode.Value, bool IsIterationVariable = false, bool IsDiscard = false)
{
    internal bool IsUsingVariable { get; init; }
    internal bool IsParams { get; init; }
    internal bool NativePointerOnly { get; init; }
    internal bool IsScoped { get; init; } = Mode == ParameterMode.Out;
}

public sealed record BorrowReturnSource(int ParameterIndex, IReadOnlyList<FieldSymbol> Fields, bool IsWholeSource = false)
{
    // -1 denotes independent static storage, never an argument position.
    public bool IsStatic => ParameterIndex == -1;
}

public sealed record FunctionSymbol(
    int Id, string Name, string Container, TypeSymbol ReturnType,
    IReadOnlyList<VariableSymbol> Parameters, SourceLocation Location, bool IsAccessibleOutsideContainer = false,
    ParameterMode ReturnMode = ParameterMode.Value)
{
    public string SourceName { get; init; } = Name;
    internal bool IsOverloaded { get; set; }
    public VariableSymbol? Receiver { get; init; }
    internal VariableSymbol? ConstructorReceiver { get; set; }
    public bool NoInlining { get; init; }
    internal NativeImport? NativeImport { get; init; }
    internal bool IsErasedPartial { get; init; }
    internal bool IsCheckedOperator { get; init; }
    public string FullName => $"{Container}.{Name}";
    public IReadOnlyList<TypeSymbol> TypeArguments { get; init; } = [];
    internal FunctionSymbol? GenericTemplate { get; set; }
    internal List<FunctionSymbol> BorrowReturnContracts { get; } = [];
    internal bool IsDelegateInvoke { get; init; }
    // A target may refine a declared source set; its indirect ABI must remain identical.
    private bool UsesDelegateAbi => IsDelegateInvoke || BorrowReturnContracts.Any(contract => contract.IsDelegateInvoke);
    private IReadOnlyList<BorrowReturnSource> borrowReturnSources = [];
    public IReadOnlyList<BorrowReturnSource> BorrowReturnSources
    {
        get
        {
            if (GenericTemplate is not { } template) return borrowReturnSources;
            var sources = template.BorrowReturnSources;
            if (!sources.Any(source => source.Fields.Count != 0)) return sources;
            return sources.Select(source =>
            {
                if (source.IsStatic || source.Fields.Count == 0) return source;
                var type = Parameters[source.ParameterIndex].Type;
                var fields = new List<FieldSymbol>();
                foreach (var field in source.Fields)
                {
                    var actual = ((NamedTypeSymbol)type).Fields[field.Index];
                    fields.Add(actual); type = actual.Type;
                }
                return new BorrowReturnSource(source.ParameterIndex, fields, source.IsWholeSource);
            }).ToArray();
        }
        internal set => borrowReturnSources = value;
    }
    // Convenience projection; call lowering uses the complete candidate set.
    public BorrowReturnSource? BorrowReturn => BorrowReturnSources.Count == 1 ? BorrowReturnSources[0] : null;
    public bool MayReturnFrom(int index) => BorrowReturnSources.Any(source => source.ParameterIndex == index);
    public bool HasBorrowedResult => ReturnMode != ParameterMode.Value || ReturnType.IsBorrowedValue;
    public bool PassesArrayParts(int index) => !UsesDelegateAbi && Parameters[index] is { Mode: ParameterMode.In, Type: ArrayTypeSymbol } &&
        !MayReturnFrom(index);
    public bool PassesListParts(int index) => !UsesDelegateAbi && Parameters[index] is { Mode: ParameterMode.In, Type: ListTypeSymbol } &&
        !MayReturnFrom(index);
    public bool PassesObjectPayload(int index) => !UsesDelegateAbi && Parameters[index] is { Mode: ParameterMode.In, Type: NamedTypeSymbol { IsStruct: false } } &&
        !BorrowReturnSources.Any(source => source.ParameterIndex == index && source.Fields.Count == 0);
}

public abstract record HirNode(SourceLocation Location);
public abstract record HirExpression(TypeSymbol Type, SourceLocation Location) : HirNode(Location);
public sealed record HirConstant(long Value, TypeSymbol ConstantType, SourceLocation Location)
    : HirExpression(ConstantType, Location);
public sealed record HirSizeOf(TypeSymbol OperandType, SourceLocation Location) : HirExpression(TypeSymbol.Int, Location);
public sealed record HirStringLiteral(byte[] Utf8, SourceLocation Location) : HirExpression(TypeSymbol.String, Location);
public sealed record HirConsoleReadLine(TypeSymbol ResultType, SourceLocation Location)
    : HirExpression(ResultType, Location);
public sealed record HirConsoleWrite(HirExpression Value, SourceLocation Location, HirExpression? IsError = null)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirStringInterpolation(IReadOnlyList<HirExpression> Parts, SourceLocation Location)
    : HirExpression(TypeSymbol.String, Location);
public sealed record HirStringFromUtf8(VariantTypeSymbol ResultType, HirExpression Bytes, FunctionSymbol Validator, SourceLocation Location)
    : HirExpression(ResultType, Location);
public sealed record HirVariable(VariableSymbol Variable, SourceLocation Location)
    : HirExpression(Variable.Type, Location);
public sealed record HirFunctionAddress(DelegateTypeSymbol DelegateType, FunctionSymbol Function, SourceLocation Location)
    : HirExpression(DelegateType, Location);
public sealed record HirIsPattern(HirExpression Input, IReadOnlyList<ScalarPatternRange> Matches,
    IReadOnlyList<VariableSymbol> Bindings, bool IsIrrefutable, SourceLocation Location)
    : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirPatternBinding(VariableSymbol Variable, HirExpression Value);
public sealed record HirPatternQuery(IReadOnlyList<HirDeclare> Locals, HirExpression Test,
    IReadOnlyList<HirPatternBinding> Bindings, SourceLocation Location) : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirUnary(UnaryOperator Operator, HirExpression Operand, TypeSymbol ResultType, SourceLocation Location)
    : HirExpression(ResultType, Location)
{
    public bool IsChecked { get; init; }
}
public sealed record HirLiftedOperation(IReadOnlyList<HirDeclare> Snapshots, HirExpression Result, SourceLocation Location)
    : HirExpression(Result.Type, Location);
public sealed record HirTupleComparison(IReadOnlyList<HirDeclare> Snapshots, HirExpression Result, SourceLocation Location)
    : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirBinary(HirExpression Left, BinaryOperator Operator, HirExpression Right,
    TypeSymbol ResultType, SourceLocation Location) : HirExpression(ResultType, Location)
{
    public bool IsChecked { get; init; }
    internal bool HasStableStringOperands { get; init; }
}
public sealed record HirField(HirExpression Receiver, FieldSymbol Field, SourceLocation Location, bool IsConstructorTarget = false)
    : HirExpression(Field.Type, Location)
{
    internal bool IsPropertySetTarget { get; init; }
}
public sealed record HirNewArray(ArrayTypeSymbol ArrayType, HirExpression Length, IReadOnlyList<HirExpression> Initializers,
    SourceLocation Location) : HirExpression(ArrayType, Location);
public sealed record HirCollectionElement(HirExpression Value, bool Spread);
public sealed record HirCollection(SequenceTypeSymbol CollectionType, IReadOnlyList<HirCollectionElement> Elements,
    SourceLocation Location) : HirExpression(CollectionType, Location);
public sealed record HirStackAlloc(SpanTypeSymbol ViewType, HirExpression Length, IReadOnlyList<HirExpression> Initializers,
    SourceLocation Location) : HirExpression(ViewType, Location);
public sealed record HirNewList(ListTypeSymbol ListType, HirExpression Capacity, SourceLocation Location)
    : HirExpression(ListType, Location)
{
    public IReadOnlyList<HirExpression> Initializers { get; init; } = [];
}
public sealed record HirListAdd(HirExpression Receiver, HirExpression Value, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListAddRange(HirExpression Receiver, HirExpression Source, bool Self, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirPatternListRange(HirExpression Receiver, VariableSymbol Target,
    HirExpression Source, VariableSymbol Input, HirStatement Body, SourceLocation Location,
    HirExpression? Index = null, bool SourceFirst = false)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListInsertRange(HirExpression Receiver, HirExpression Index, HirExpression Source, bool SourceFirst, bool Self, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListInsert(HirExpression Receiver, HirExpression Index, HirExpression Item, bool ItemFirst, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListRemoveRange(HirExpression Receiver, HirExpression Index, HirExpression Count, bool CountFirst, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListCopyTo(HirExpression Receiver, IReadOnlyList<HirExpression> Arguments,
    IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirArrayCopy(IReadOnlyList<HirExpression> Arguments, IReadOnlyList<int> ArgumentEvaluationOrder,
    bool Self, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListReverse(HirExpression Receiver, IReadOnlyList<HirExpression> Arguments,
    IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirSequenceForEach(HirExpression Receiver, HirExpression Action, IReadOnlyList<int> ArgumentEvaluationOrder,
    SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
// Array facade calls preserve 0 (source) / 1 (converter) argument order; List uses receiver first.
public sealed record HirListConvertAll(HirExpression Receiver, HirExpression Converter, ListTypeSymbol ListType, SourceLocation Location,
    IReadOnlyList<int>? ArgumentEvaluationOrder = null)
    : HirExpression(ListType, Location);
public enum ListPredicateQueryKind { FindIndex, Exists, TrueForAll, Find, FindLast, FindLastIndex, FindAll }
// Array facade calls include -1 for the source in argument evaluation order.
public sealed record HirListPredicateQuery(HirExpression Receiver, ListPredicateQueryKind Kind,
    IReadOnlyList<HirExpression> Arguments, IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location,
    ListTypeSymbol? ResultListType = null)
    : HirExpression(Kind == ListPredicateQueryKind.FindAll ? ResultListType ?? Receiver.Type : Kind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast
        ? ((SequenceTypeSymbol)Receiver.Type).ElementType
        : Kind is ListPredicateQueryKind.FindIndex or ListPredicateQueryKind.FindLastIndex ? TypeSymbol.Int : TypeSymbol.Bool, Location);
// Array facade calls include -1 in evaluation order for the source argument.
public sealed record HirListIndexSearch(HirExpression Receiver, IReadOnlyList<HirExpression> Arguments,
    IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location, FunctionSymbol? Equality = null, bool Reverse = false)
    : HirExpression(TypeSymbol.Int, Location);
public sealed record HirListRemoveAll(HirExpression Receiver, HirExpression Match, SourceLocation Location)
    : HirExpression(TypeSymbol.Int, Location);
public sealed record HirListRemove(HirExpression Receiver, HirExpression Item, SourceLocation Location, FunctionSymbol? Equality = null)
    : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirListRemoveAt(HirExpression Receiver, HirExpression Index, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListClear(HirExpression Receiver, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListCapacity(HirExpression Receiver, SourceLocation Location) : HirExpression(TypeSymbol.Int, Location);
public sealed record HirListSetCapacity(HirExpression Receiver, HirExpression Capacity, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListTrimExcess(HirExpression Receiver, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirListEnsureCapacity(HirExpression Receiver, HirExpression Capacity, SourceLocation Location)
    : HirExpression(TypeSymbol.Int, Location);
// A null second needle represents single-value search; ReturnsFound selects a bool result.
public sealed record HirIndexOfAny(HirExpression Receiver, HirExpression First, HirExpression? Second, SourceLocation Location, bool ReturnsFound = false, HirExpression? Third = null, FunctionSymbol? Equality = null, bool Reverse = false)
    : HirExpression(ReturnsFound ? TypeSymbol.Bool : TypeSymbol.Int, Location);
public sealed record HirIndexOfAnyValues(HirExpression Receiver, HirExpression Values, SourceLocation Location, FunctionSymbol? Equality = null, bool Reverse = false)
    : HirExpression(TypeSymbol.Int, Location);
// Array static calls include -1 for the source; 0/1/2/3 denote index/count/value/comparer.
public sealed record HirBinarySearch(HirExpression Receiver, HirExpression Value, SourceLocation Location,
    HirExpression? Comparer = null, FunctionSymbol? Compare = null, bool ComparerFirst = false,
    FunctionSymbol? Comparable = null, bool NeedleReceiver = false, HirExpression? Index = null, HirExpression? Count = null,
    IReadOnlyList<int>? ArgumentEvaluationOrder = null)
    : HirExpression(TypeSymbol.Int, Location);
// Array static calls include -1 for the source; 0/1/2 denote index/count/comparison.
public sealed record HirSort(HirExpression Receiver, SourceLocation Location, HirExpression? Comparison = null,
    FunctionSymbol? Compare = null, FunctionSymbol? Comparable = null, HirExpression? Index = null, HirExpression? Count = null,
    IReadOnlyList<int>? ArgumentEvaluationOrder = null) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirSequenceEqual(HirExpression Left, HirExpression Right, SourceLocation Location, FunctionSymbol? Equality = null)
    : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirArrayReverse(IReadOnlyList<HirExpression> Arguments,
    IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirSpanReverse(HirExpression Receiver, SourceLocation Location)
    : HirExpression(TypeSymbol.Void, Location);
// Array static calls preserve parameter positions: array/value/startIndex/count.
public sealed record HirSpanFill(HirExpression Receiver, HirExpression Value, SourceLocation Location,
    HirExpression? StartIndex = null, HirExpression? Count = null, IReadOnlyList<int>? ArgumentEvaluationOrder = null)
    : HirExpression(TypeSymbol.Void, Location);
public sealed record HirSpanCopy(HirExpression Receiver, HirExpression Target, bool Try, SourceLocation Location)
    : HirExpression(Try ? TypeSymbol.Bool : TypeSymbol.Void, Location);
public sealed record HirSpanToArray(ArrayTypeSymbol ArrayType, HirExpression Receiver, SourceLocation Location)
    : HirExpression(ArrayType, Location);
public sealed record HirListGetRange(HirExpression Receiver, IReadOnlyList<HirExpression> Arguments,
    IReadOnlyList<int> ArgumentEvaluationOrder, SourceLocation Location) : HirExpression(Receiver.Type, Location);
public sealed record HirListSlice(ListTypeSymbol ListType, HirExpression Receiver, SourceLocation Location)
    : HirExpression(ListType, Location);
public sealed record HirIntoArray(ArrayTypeSymbol ArrayType, HirExpression Receiver, SourceLocation Location)
    : HirExpression(ArrayType, Location);
public sealed record HirIntoIterator(IteratorTypeSymbol IteratorType, HirExpression Receiver, SourceLocation Location)
    : HirExpression(IteratorType, Location);
public sealed record HirVariant(VariantTypeSymbol VariantType, int Tag, HirExpression? Payload, SourceLocation Location)
    : HirExpression(VariantType, Location);
public sealed record HirVariantTest(HirExpression Receiver, int Tag, SourceLocation Location)
    : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirVariantUnwrap(HirExpression Receiver, int Tag, SourceLocation Location)
    : HirExpression(Tag == 2 ? ((VariantTypeSymbol)Receiver.Type).ErrorType! : ((VariantTypeSymbol)Receiver.Type).ValueType, Location);
public sealed record HirVariantPeek(HirExpression Receiver, int Tag, SourceLocation Location)
    : HirExpression(Tag == 2 ? ((VariantTypeSymbol)Receiver.Type).ErrorType! : ((VariantTypeSymbol)Receiver.Type).ValueType, Location);
public sealed record HirIndex(HirExpression Receiver, HirExpression Index, SourceLocation Location, bool FromEnd = false)
    : HirExpression(((SequenceTypeSymbol)Receiver.Type).ElementType, Location)
{
    public bool EncodedIndex { get; init; }
}
public sealed record HirView(SpanTypeSymbol ViewType, HirExpression Receiver, HirExpression? Start, HirExpression? Length,
    SourceLocation Location) : HirExpression(ViewType, Location)
{
    public bool LengthFirst { get; init; }
}
public sealed record HirEmptyView(SpanTypeSymbol ViewType, SourceLocation Location) : HirExpression(ViewType, Location);
public sealed record HirStaticView(SpanTypeSymbol ViewType, IReadOnlyList<HirExpression> Initializers, byte[] Data,
    SourceLocation Location) : HirExpression(ViewType, Location);
public sealed record HirRange(SpanTypeSymbol ViewType, HirExpression Receiver, HirExpression? Start, HirExpression? End,
    bool StartFromEnd, bool EndFromEnd, SourceLocation Location) : HirExpression(ViewType, Location)
{
    public bool StartEncoded { get; init; }
    public bool EndEncoded { get; init; }
    public HirExpression? RangeValue { get; init; }
}
public sealed record HirArrayLength(HirExpression Receiver, SourceLocation Location) : HirExpression(TypeSymbol.Int, Location);
public sealed record HirDefault(TypeSymbol ValueType, SourceLocation Location) : HirExpression(ValueType, Location);
public sealed record HirFieldInitializer(FieldSymbol Field, HirExpression Value);
public sealed record HirNewStruct(NamedTypeSymbol StructType, IReadOnlyList<HirFieldInitializer> Initializers,
    SourceLocation Location, HirCall? Constructor = null) : HirExpression(StructType, Location);
public sealed record HirTupleConvert(HirExpression Input, VariableSymbol Snapshot, HirNewStruct Result,
    SourceLocation Location) : HirExpression(Result.Type, Location);
public sealed record HirDeconstruction(IReadOnlyList<HirDeclare> Locals, HirCall Call, HirNewStruct Result,
    SourceLocation Location) : HirExpression(Result.Type, Location);
public sealed record HirTupleAssignment(IReadOnlyList<HirExpression?> Targets, HirDeclare Input,
    IReadOnlyList<HirDeclare> Values, HirNewStruct Result, SourceLocation Location) : HirExpression(Result.Type, Location);
public sealed record HirNewObject(NamedTypeSymbol ObjectType, IReadOnlyList<HirFieldInitializer> Initializers,
    SourceLocation Location, HirCall? Constructor = null) : HirExpression(ObjectType, Location);
public sealed record HirObjectInitialization(HirExpression Creation, VariableSymbol Receiver,
    IReadOnlyList<HirStatement> Operations, SourceLocation Location) : HirExpression(Creation.Type, Location)
{
    public HirObjectInitialization(HirExpression creation, VariableSymbol receiver,
        IReadOnlyList<HirExpression> operations, SourceLocation location)
        : this(creation, receiver, operations.Select(operation => (HirStatement)new HirExpressionStatement(operation, operation.Location)).ToArray(), location) { }
}
public sealed record HirPropertyTarget(FunctionSymbol Setter, HirExpression? Receiver, IReadOnlyList<HirExpression> Indices, SourceLocation Location)
    : HirExpression(Setter.Parameters[^1].Type, Location)
{
    internal IReadOnlyList<int>? IndexEvaluationOrder { get; init; }
}
public sealed record HirTuplePropertyTarget(HirPropertyTarget Target, VariableSymbol? Receiver,
    IReadOnlyList<HirDeclare> Indices, HirCall Setter, SourceLocation Location) : HirExpression(Target.Type, Location);
public sealed record HirPropertyWrite(HirCall Call, TypeSymbol ValueType, SourceLocation Location) : HirExpression(ValueType, Location);
public sealed record HirPropertyUpdate(HirPropertyTarget Target, VariableSymbol? Receiver, IReadOnlyList<VariableSymbol> Indices,
    HirDeclare Previous, HirExpression Update, HirCall Setter, SourceLocation Location, bool OnlyWhenNull = false) : HirExpression(Update.Type, Location);
public sealed record HirDispose(HirExpression Value, SourceLocation Location) : HirExpression(TypeSymbol.Void, Location);
public sealed record HirDiscardAssignment(HirExpression Value, SourceLocation Location) : HirExpression(Value.Type, Location);
public sealed record HirAssign(HirExpression Target, HirExpression Value, SourceLocation Location,
    BinaryOperator? CompoundOperator = null)
    : HirExpression(Target.Type, Location)
{
    public bool IsChecked { get; init; }
    public VariableSymbol? Previous { get; init; }
    public bool IsPostfix { get; init; }
}
public sealed record HirCoalesceAssign(HirExpression Target, HirExpression Value, TypeSymbol ResultType,
    SourceLocation Location) : HirExpression(ResultType, Location);
public sealed record HirConditionalAccess(HirExpression Input, VariableSymbol Receiver, HirExpression Access,
    TypeSymbol ResultType, SourceLocation Location) : HirExpression(ResultType, Location);
public sealed record HirIncrement(HirExpression Target, int Delta, bool IsPostfix, SourceLocation Location)
    : HirExpression(Target.Type, Location)
{
    public bool IsChecked { get; init; }
}
public sealed record HirNullableDefault(HirExpression Receiver, HirExpression Fallback, SourceLocation Location)
    : HirExpression(((VariantTypeSymbol)Receiver.Type).ValueType, Location);
public sealed record HirNullableUpdate(HirExpression Target, VariableSymbol Previous, HirExpression Value,
    bool IsPostfix, SourceLocation Location) : HirExpression(Target.Type, Location);
public sealed record HirCall(FunctionSymbol Function, IReadOnlyList<HirExpression> Arguments, SourceLocation Location)
    : HirExpression(Function.ReturnType, Location)
{
    // Arguments use formal parameter order; this permutation retains source evaluation order.
    internal IReadOnlyList<int>? ArgumentEvaluationOrder { get; init; }
    public HirExpression? Callable { get; init; }
}
public sealed record HirBorrowArgument(HirExpression Value, ParameterMode Mode, SourceLocation Location)
    : HirExpression(Value.Type, Location);
public sealed record HirConditional(HirExpression Condition, HirExpression WhenTrue, HirExpression WhenFalse,
    SourceLocation Location) : HirExpression(WhenTrue.Type, Location);
public sealed record HirConditionalReference(HirExpression Condition, HirExpression WhenTrue, HirExpression WhenFalse,
    SourceLocation Location, bool ReadOnly = false) : HirExpression(WhenTrue.Type, Location);
// Integer values or FloatingPatterns coordinates, selected by the input type.
public readonly record struct ScalarPatternRange(Int128 Min, Int128 Max);
public sealed record HirStringDiscriminant(HirExpression Input, IReadOnlyList<HirStringLiteral> Values,
    FunctionSymbol Equal, SourceLocation Location) : HirExpression(TypeSymbol.Int, Location);
public sealed record HirSwitchArm(IReadOnlyList<ScalarPatternRange> Matches, IReadOnlyList<VariableSymbol> Bindings,
    HirExpression? Guard, HirExpression Value)
{
    public IReadOnlyList<VariableSymbol> OutputLocals { get; init; } = [];
    public HirExpression? Test { get; init; }
}
public sealed record HirSwitch(HirExpression Input, VariableSymbol Variable, IReadOnlyList<HirSwitchArm> Arms,
    TypeSymbol ResultType, SourceLocation Location) : HirExpression(ResultType, Location)
{
    public bool PreservesCopyReceiver { get; init; }
}

public sealed record VariantPatternCase(int Tag, IReadOnlyList<ScalarPatternRange> Matches);
public sealed record VariantPatternBinding(VariableSymbol Variable, VariableSymbol? GuardVariable, int Tag);
public sealed record HirVariantIsPattern(HirExpression Input, IReadOnlyList<VariantPatternCase> Cases,
    IReadOnlyList<VariantPatternBinding> Bindings, SourceLocation Location) : HirExpression(TypeSymbol.Bool, Location);
public sealed record HirVariantSwitchArm(IReadOnlyList<VariantPatternCase> Cases, IReadOnlyList<VariantPatternBinding> Bindings,
    HirExpression? Guard, HirExpression Value)
{
    public IReadOnlyList<VariableSymbol> OutputLocals { get; init; } = [];
}
public sealed record HirVariantSwitch(HirExpression Input, VariableSymbol Variable, IReadOnlyList<HirVariantSwitchArm> Arms,
    TypeSymbol ResultType, SourceLocation Location) : HirExpression(ResultType, Location);

public abstract record HirStatement(SourceLocation Location) : HirNode(Location);
public sealed record HirBlock(IReadOnlyList<HirStatement> Statements, SourceLocation Location,
    SourceLocation? EndLocation = null, bool CreatesScope = true) : HirStatement(Location);
public sealed record HirDeclare(VariableSymbol Variable, HirExpression? Initializer, SourceLocation Location)
    : HirStatement(Location);
public sealed record HirExpressionStatement(HirExpression Expression, SourceLocation Location) : HirStatement(Location);
public sealed record HirIf(HirExpression Condition, HirStatement Then, HirStatement? Else, SourceLocation Location)
    : HirStatement(Location);
public sealed record HirSwitchLabel(IReadOnlyList<ScalarPatternRange> Matches, IReadOnlyList<VariableSymbol> Bindings, HirExpression? Guard)
{
    public HirExpression? Test { get; init; }
    public IReadOnlyList<VariantPatternCase> VariantCases { get; init; } = [];
    public IReadOnlyList<VariantPatternBinding> VariantBindings { get; init; } = [];
}
public sealed record HirSwitchSection(IReadOnlyList<HirSwitchLabel> Labels, bool IsDefault, HirBlock Body)
{
    public IReadOnlyList<VariableSymbol> Locals { get; init; } = [];
}
public sealed record HirSwitchStatement(HirExpression Input, IReadOnlyList<HirSwitchSection> Sections,
    bool Exhaustive, SourceLocation Location) : HirStatement(Location)
{
    public VariableSymbol? Variable { get; init; }
    public bool PreservesCopyReceiver { get; init; }
}
public sealed record HirWhile(HirExpression Condition, HirStatement Body, SourceLocation Location) : HirStatement(Location);
public sealed record HirDoWhile(HirStatement Body, HirExpression Condition, SourceLocation Location) : HirStatement(Location);
public sealed record HirFor(HirStatement? Initializer, HirExpression? Condition,
    IReadOnlyList<HirExpression> Incrementors, HirStatement Body, SourceLocation Location) : HirStatement(Location);
public sealed record HirForEach(VariableSymbol Variable, HirExpression Source, HirStatement Body, SourceLocation Location)
    : HirStatement(Location);
public sealed record HirReturn(HirExpression? Value, SourceLocation Location, ParameterMode Mode = ParameterMode.Value) : HirStatement(Location);
public sealed record HirBreak(SourceLocation Location) : HirStatement(Location);
public sealed record HirContinue(SourceLocation Location) : HirStatement(Location);
public sealed record HirGotoCase(int Section, SourceLocation Location) : HirStatement(Location);
public sealed record HirEmpty(SourceLocation Location) : HirStatement(Location);
public sealed record HirFunction(FunctionSymbol Symbol, HirBlock Body);
public sealed record HirProgram(IReadOnlyList<HirFunction> Functions, FunctionSymbol? EntryPoint,
    IReadOnlyList<NamedTypeSymbol> Types);
