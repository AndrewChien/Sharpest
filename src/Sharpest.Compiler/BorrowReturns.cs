namespace Sharpest.Compiler;

// Anchored, whole-source candidate inference.
internal static class BorrowReturns
{
    private const int MaximumSources = 64;

    public static void Check(HirProgram program, DiagnosticBag diagnostics)
    {

        var aliases = new Dictionary<int, HirExpression>();
        var returns = new Dictionary<int, List<HirReturn>>();
        var calls = new List<HirCall>();
        var contractTargets = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
        var views = new List<HirDeclare>();
        var choices = new List<HirConditionalReference>();
        var viewChoices = new List<HirExpression>();
        var borrowedAssignments = new List<(FunctionSymbol Function, HirAssign Assignment)>();
        FunctionSymbol visiting = null!;
        foreach (var function in program.Functions)
        {
            visiting = function.Symbol;
            contractTargets.Add(function.Symbol);
            returns[function.Symbol.Id] = [];
            Statement(function.Body, returns[function.Symbol.Id]);
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var function in program.Functions.Where(f => f.Symbol.HasBorrowedResult && f.Symbol.GenericTemplate is null))
            {
                var sources = Normalize(function.Symbol.BorrowReturnSources.Concat(returns[function.Symbol.Id]
                    .Where(r => r.Value is not null).SelectMany(r => Origins(r.Value!, function.Symbol))));
                if (sources.Count > MaximumSources)
                {
                    diagnostics.Report("SHP3011", "借用返回来源超过 64 个候选；不能截断递归扩展的来源路径。", function.Symbol.Location);
                    return;
                }
                if (!sources.SequenceEqual(function.Symbol.BorrowReturnSources, SourceComparer.Instance))
                {
                    function.Symbol.BorrowReturnSources = sources;
                    changed = true;
                }
            }
        } while (changed);

        foreach (var function in program.Functions.Where(f => f.Symbol.HasBorrowedResult))
        {
            if (function.Symbol.BorrowReturnSources.Count == 0)
                diagnostics.Report("SHP3010", "不能证明返回地址来自借用输入或独立静态视图；局部、值参数、临时地址和无锚点的递归来源不能逃逸。", function.Symbol.Location);
            foreach (var ret in returns[function.Symbol.Id])
                if (ret.Value is not null)
                {
                    var sources = Origins(ret.Value, function.Symbol, requireAll: true);
                    if (sources.Count == 0)
                        diagnostics.Report("SHP3010", "返回地址必须来自借用输入、它的固定字段路径或独立静态视图，不能返回本函数拥有的存储。", ret.Location);
                }
        }
        foreach (var function in contractTargets.Where(function => function.HasBorrowedResult))
        foreach (var contract in function.BorrowReturnContracts)
            if (function.BorrowReturnSources.Any(source => !source.IsStatic &&
                !contract.BorrowReturnSources.Any(allowed => allowed.ParameterIndex == source.ParameterIndex)))
                diagnostics.Report("SHP3044", $"{function.FullName} 的借用返回超出 {contract.FullName} 声明的来源。", function.Location);

        foreach (var call in calls.Where(c => c.Function.HasBorrowedResult))
        {
            foreach (var index in call.Function.BorrowReturnSources.Where(s => !s.IsStatic).Select(s => s.ParameterIndex).Distinct())
            {
                var input = Input(call, index);
                if (!Stable(input))
                    diagnostics.Report("SHP3010", "借用返回调用的来源必须是已有局部、参数、字段或同样稳定的借用调用，不能依赖临时存储。", input.Location);
            }
        }

        foreach (var view in views)
            if (!Stable(view.Initializer!))
                diagnostics.Report("SHP3013", "视图局部来源必须有稳定的拥有者；临时数组不能在表达式清理后继续被借用。", view.Location);

        foreach (var (function, assignment) in borrowedAssignments)
            if (Origins(assignment.Value, function, requireAll: true).Count == 0)
                diagnostics.Report("SHP3010", "借用字段必须来自构造函数的借用输入或独立静态视图；局部拥有存储不能进入返回的聚合。", assignment.Location);

        foreach (var choice in choices)
            if (!Stable(choice))
                diagnostics.Report("SHP3010", "条件 ref 的所有候选都必须来自稳定位置，不能依赖临时存储。", choice.Location);

        foreach (var choice in viewChoices)
            if (!Stable(choice))
                diagnostics.Report("SHP3013", "分支借用值的所有候选都必须有稳定的拥有者，不能依赖临时存储。", choice.Location);

        static HirExpression Input(HirCall call, int index) => call.Arguments[index] is HirBorrowArgument borrowed ? borrowed.Value : call.Arguments[index];

        IReadOnlyList<BorrowReturnSource> Origins(HirExpression expression, FunctionSymbol function, bool requireAll = false)
        {
            switch (expression)
            {
                case HirVariable variable:
                    if (variable.Variable == function.ConstructorReceiver && variable.Type is NamedTypeSymbol { IsRefLike: true })
                    {
                        var inputs = function.Parameters.Select((p, i) => (p, i))
                            .Where(x => !x.p.IsScoped && (x.p.Type.IsBorrowedValue || x.p.Mode is ParameterMode.In or ParameterMode.Ref))
                            .Select(x => new BorrowReturnSource(x.i, [])).ToArray();
                        // Every borrowed field assignment is checked separately below.
                        return inputs.Length == 0 ? [new(-1, [])] : inputs;
                    }
                    if (variable.Variable.IsScoped) return [];
                    if (aliases.TryGetValue(variable.Variable.Id, out var source)) return Origins(source, function, requireAll);
                    for (var i = 0; i < function.Parameters.Count; i++)
                        if (function.Parameters[i].Id == variable.Variable.Id && (variable.Variable.Mode is ParameterMode.In or ParameterMode.Ref || variable.Type.IsBorrowedValue))
                            return [new(i, [])];
                    return [];
                case HirConditionalReference choice:
                    var first = Origins(choice.WhenTrue, function, requireAll);
                    var second = Origins(choice.WhenFalse, function, requireAll);
                    return requireAll && (first.Count == 0 || second.Count == 0) ? [] : Normalize(first.Concat(second));
                case HirLiftedOperation operation when operation.Type.IsBorrowedValue:
                    return Origins(operation.Result, function, requireAll);
                case HirConditional choice when choice.Type.IsBorrowedValue:
                    var trueSources = Origins(choice.WhenTrue, function, requireAll);
                    var falseSources = Origins(choice.WhenFalse, function, requireAll);
                    return requireAll && (trueSources.Count == 0 || falseSources.Count == 0) ? [] : Normalize(trueSources.Concat(falseSources));
                case HirSwitch selection when selection.Type.IsBorrowedValue:
                    return ArmOrigins(selection.Arms.Select(arm => arm.Value), function, requireAll);
                case HirVariantSwitch selection when selection.Type.IsBorrowedValue:
                    return ArmOrigins(selection.Arms.Select(arm => arm.Value), function, requireAll);
                case HirDiscardAssignment discarded when discarded.Type.IsBorrowedValue:
                    return Origins(discarded.Value, function, requireAll);
                case HirUnary { Operator: UnaryOperator.Identity } snapshot when snapshot.Type.IsBorrowedValue:
                    return Origins(snapshot.Operand, function, requireAll);
                case HirEmptyView or HirStaticView: return [new(-1, [])];
                case HirRange range: return Origins(range.Receiver, function, requireAll);
                case HirView view: return Origins(view.Receiver, function, requireAll);
                // Dynamic element addresses retain the entire sequence anchor;
                // their actual pointer is carried separately by LIR.
                case HirIndex index:
                    return Normalize(Origins(index.Receiver, function, requireAll)
                        .Select(owner => owner with { IsWholeSource = true }));
                case HirAssign { IsPostfix: false, Target: HirField { IsPropertySetTarget: true } } assignment:
                    return Origins(assignment.Target, function, requireAll);
                case HirCoalesceAssign assignment:
                    return Origins(assignment.Target, function, requireAll);
                case HirNewStruct { Constructor: { } constructor }:
                    return Origins(constructor, function, requireAll);
                case HirField field when field.Receiver.Type is NamedTypeSymbol { IsRefLike: true }:
                    return field.Type.IsBorrowedValue ? Origins(field.Receiver, function, requireAll) : [];
                case HirField field:
                    return Normalize(Origins(field.Receiver, function, requireAll).Select(owner => owner.IsWholeSource ? owner : owner with { Fields = [.. owner.Fields, field.Field] }));
                case HirCall call when call.Function.HasBorrowedResult:
                    var result = new List<BorrowReturnSource>();
                    foreach (var candidate in call.Function.BorrowReturnSources)
                    {
                        if (candidate.IsStatic) { result.Add(candidate); continue; }
                        var inputs = Origins(Input(call, candidate.ParameterIndex), function, requireAll);
                        if (inputs.Count == 0) return [];
                        result.AddRange(inputs.Select(input => input with {
                            Fields = input.IsWholeSource ? input.Fields : [.. input.Fields, .. candidate.Fields],
                            IsWholeSource = input.IsWholeSource || candidate.IsWholeSource }));
                    }
                    return Normalize(result);
                default: return [];
            }
        }

        IReadOnlyList<BorrowReturnSource> ArmOrigins(IEnumerable<HirExpression> values, FunctionSymbol function, bool requireAll)
        {
            var sources = values.Select(value => Origins(value, function, requireAll)).ToArray();
            return requireAll && sources.Any(source => source.Count == 0) ? [] : Normalize(sources.SelectMany(source => source));
        }

        bool Stable(HirExpression expression) => expression switch
        {
            HirVariable variable => !aliases.TryGetValue(variable.Variable.Id, out var source) || Stable(source),
            HirDiscardAssignment discarded when discarded.Type.IsBorrowedValue => Stable(discarded.Value),
            HirUnary { Operator: UnaryOperator.Identity } snapshot when snapshot.Type.IsBorrowedValue => Stable(snapshot.Operand),
            HirLiftedOperation operation when operation.Type.IsBorrowedValue => Stable(operation.Result),
            HirEmptyView or HirStaticView or HirStackAlloc or HirCollection { Type: SpanTypeSymbol } => true,
            HirRange range => Stable(range.Receiver),
            HirView view => Stable(view.Receiver),
            HirAssign { IsPostfix: false, Target: HirField { IsPropertySetTarget: true } } assignment => Stable(assignment.Target),
            HirCoalesceAssign assignment => Stable(assignment.Target),
            HirConditionalReference choice => Stable(choice.WhenTrue) && Stable(choice.WhenFalse),
            HirConditional choice when choice.Type.IsBorrowedValue => Stable(choice.WhenTrue) && Stable(choice.WhenFalse),
            HirSwitch selection when selection.Type.IsBorrowedValue => selection.Arms.All(arm => Stable(arm.Value)),
            HirVariantSwitch selection when selection.Type.IsBorrowedValue => selection.Arms.All(arm => Stable(arm.Value)),
            HirNewStruct { Constructor: { } constructor } => Stable(constructor),
            HirField field => Stable(field.Receiver),
            HirIndex index => Stable(index.Receiver),
            HirCall call when call.Function.HasBorrowedResult => call.Function.BorrowReturnSources.Count != 0 &&
                call.Function.BorrowReturnSources.All(source => source.IsStatic || Stable(Input(call, source.ParameterIndex))),
            _ => false
        };

        void Statement(HirStatement statement, List<HirReturn> result)
        {
            switch (statement)
            {
                case HirBlock block: foreach (var child in block.Statements) Statement(child, result); break;
                case HirDeclare declaration:
                    if (declaration.Initializer is HirBorrowArgument borrowed) aliases.Add(declaration.Variable.Id, borrowed.Value);
                    else if (declaration.Variable.Type.IsBorrowedValue && declaration.Initializer is not null)
                    {
                        aliases.Add(declaration.Variable.Id, declaration.Initializer);
                        views.Add(declaration);
                    }
                    if (declaration.Initializer is not null) Expression(declaration.Initializer);
                    break;
                case HirReturn ret: result.Add(ret); if (ret.Value is not null) Expression(ret.Value); break;
                case HirExpressionStatement expression: Expression(expression.Expression); break;
                case HirIf branch:
                    Expression(branch.Condition); Statement(branch.Then, result); if (branch.Else is not null) Statement(branch.Else, result);
                    break;
                case HirSwitchStatement selection:
                    Expression(selection.Input);
                    if (selection.Variable is not null) aliases.TryAdd(selection.Variable.Id, selection.Input);
                    foreach (var section in selection.Sections)
                    {
                        foreach (var label in section.Labels)
                        {
                            if (label.Test is not null) Expression(label.Test);
                            if (label.Guard is not null) Expression(label.Guard);
                        }
                        Statement(section.Body, result);
                    }
                    break;
                case HirForEach loop: Expression(loop.Source); Statement(loop.Body, result); break;
                case HirWhile loop: Expression(loop.Condition); Statement(loop.Body, result); break;
                case HirDoWhile loop: Statement(loop.Body, result); Expression(loop.Condition); break;
                case HirFor loop:
                    if (loop.Initializer is not null) Statement(loop.Initializer, result);
                    if (loop.Condition is not null) Expression(loop.Condition);
                    foreach (var incrementor in loop.Incrementors) Expression(incrementor);
                    Statement(loop.Body, result); break;
            }
        }

        void Expression(HirExpression expression)
        {
            switch (expression)
            {
                case HirFunctionAddress address: contractTargets.Add(address.Function); break;
                case HirCall call:
                    if (call.Function.IsErasedPartial) break;
                    calls.Add(call);
                    if (call.Callable is { } callable) Expression(callable);
                    foreach (var argument in call.Arguments) Expression(argument);
                    break;
                case HirBorrowArgument borrowed: Expression(borrowed.Value); break;
                case HirField field: Expression(field.Receiver); break;
                case HirIndex index: Expression(index.Receiver); Expression(index.Index); break;
                case HirRange range:
                    Expression(range.Receiver);
                    if (range.Start is not null) Expression(range.Start);
                    if (range.End is not null) Expression(range.End);
                    if (range.RangeValue is not null) Expression(range.RangeValue);
                    break;
                case HirView view: Expression(view.Receiver); if (view.Start is not null) Expression(view.Start); if (view.Length is not null) Expression(view.Length); break;
                case HirArrayLength length: Expression(length.Receiver); break;
                case HirNewList list:
                    Expression(list.Capacity);
                    foreach (var initializer in list.Initializers) Expression(initializer);
                    break;
                case HirCollection collection:
                    foreach (var element in collection.Elements) Expression(element.Value);
                    break;
                case HirStaticView view:
                    foreach (var value in view.Initializers) Expression(value);
                    break;
                case HirListAdd add: Expression(add.Receiver); Expression(add.Value); break;
                case HirListAddRange add: Expression(add.Receiver); Expression(add.Source); break;
                case HirPatternListRange add:
                    aliases.Add(add.Target.Id, add.Receiver);
                    // Owning source temporaries survive this entire expression;
                    // only borrowed handles need their underlying input origins.
                    if (add.Source.Type.IsBorrowedValue)
                    {
                        aliases.Add(add.Input.Id, add.Source);
                        views.Add(new HirDeclare(add.Input, add.Source, add.Source.Location));
                    }
                    Expression(add.Receiver);
                    if (add.Index is not null && !add.SourceFirst) Expression(add.Index);
                    Expression(add.Source);
                    if (add.Index is not null && add.SourceFirst) Expression(add.Index);
                    Statement(add.Body, returns[visiting.Id]);
                    break;
                case HirListInsertRange insert:
                    Expression(insert.Receiver);
                    Expression(insert.SourceFirst ? insert.Source : insert.Index);
                    Expression(insert.SourceFirst ? insert.Index : insert.Source);
                    break;
                case HirListInsert insert:
                    Expression(insert.Receiver);
                    Expression(insert.ItemFirst ? insert.Item : insert.Index);
                    Expression(insert.ItemFirst ? insert.Index : insert.Item);
                    break;
                case HirListRemoveRange remove:
                    Expression(remove.Receiver);
                    Expression(remove.CountFirst ? remove.Count : remove.Index);
                    Expression(remove.CountFirst ? remove.Index : remove.Count);
                    break;
                case HirListCopyTo copy:
                    Expression(copy.Receiver);
                    foreach (var index in copy.ArgumentEvaluationOrder) Expression(copy.Arguments[index]);
                    break;
                case HirArrayReverse reverse:
                    foreach (var index in reverse.ArgumentEvaluationOrder) Expression(reverse.Arguments[index]);
                    break;
                case HirArrayCopy copy:
                    foreach (var index in copy.ArgumentEvaluationOrder) Expression(copy.Arguments[index]);
                    break;
                case HirListReverse reverse:
                    Expression(reverse.Receiver);
                    foreach (var index in reverse.ArgumentEvaluationOrder) Expression(reverse.Arguments[index]);
                    break;
                case HirSequenceForEach traversal:
                    foreach (var index in traversal.ArgumentEvaluationOrder)
                        Expression(index == 0 ? traversal.Receiver : traversal.Action);
                    break;
                case HirListConvertAll conversion:
                    foreach (var index in conversion.ArgumentEvaluationOrder ?? [0, 1])
                        Expression(index == 0 ? conversion.Receiver : conversion.Converter);
                    break;
                case HirListPredicateQuery query:
                    if (query.Receiver.Type is not ArrayTypeSymbol) Expression(query.Receiver);
                    foreach (var index in query.ArgumentEvaluationOrder) Expression(index == -1 ? query.Receiver : query.Arguments[index]);
                    break;
                case HirListIndexSearch search:
                    if (search.Receiver.Type is not ArrayTypeSymbol) Expression(search.Receiver);
                    foreach (var index in search.ArgumentEvaluationOrder)
                        Expression(index == -1 ? search.Receiver : search.Arguments[index]);
                    break;
                case HirListRemoveAll remove: Expression(remove.Receiver); Expression(remove.Match); break;
                case HirListRemove remove: Expression(remove.Receiver); Expression(remove.Item); break;
                case HirListRemoveAt remove: Expression(remove.Receiver); Expression(remove.Index); break;
                case HirListClear clear: Expression(clear.Receiver); break;
                case HirListCapacity capacity: Expression(capacity.Receiver); break;
                case HirListSetCapacity set: Expression(set.Receiver); Expression(set.Capacity); break;
                case HirListTrimExcess trim: Expression(trim.Receiver); break;
                case HirListEnsureCapacity reserve: Expression(reserve.Receiver); Expression(reserve.Capacity); break;
                case HirVariant variant: if (variant.Payload is not null) Expression(variant.Payload); break;
                case HirVariantTest test: Expression(test.Receiver); break;
                case HirVariantUnwrap unwrap: Expression(unwrap.Receiver); break;
                case HirVariantPeek peek: Expression(peek.Receiver); break;
                case HirIntoIterator iteration: Expression(iteration.Receiver); break;
                case HirIntoArray conversion: Expression(conversion.Receiver); break;
                case HirIndexOfAny search:
                    Expression(search.Receiver); Expression(search.First);
                    if (search.Second is not null) Expression(search.Second);
                    if (search.Third is not null) Expression(search.Third);
                    break;
                case HirIndexOfAnyValues search: Expression(search.Receiver); Expression(search.Values); break;
                case HirBinarySearch search:
                    if (search.Receiver.Type is not ArrayTypeSymbol) Expression(search.Receiver);
                    if (search.ArgumentEvaluationOrder is { } searchOrder)
                    {
                        foreach (var position in searchOrder)
                            switch (position)
                            {
                                case -1: Expression(search.Receiver); break;
                                case 0 when search.Index is not null: Expression(search.Index); break;
                                case 1 when search.Count is not null: Expression(search.Count); break;
                                case 2: Expression(search.Value); break;
                                case 3 when search.Comparer is not null: Expression(search.Comparer); break;
                            }
                    }
                    else
                    {
                        if (search.ComparerFirst) Expression(search.Comparer!);
                        Expression(search.Value);
                        if (search.Comparer is not null && !search.ComparerFirst) Expression(search.Comparer);
                    }
                    break;
                case HirSort sort:
                    if (sort.Receiver.Type is not ArrayTypeSymbol) Expression(sort.Receiver);
                    foreach (var position in sort.ArgumentEvaluationOrder ?? [0, 1, 2])
                        switch (position)
                        {
                            case -1: Expression(sort.Receiver); break;
                            case 0 when sort.Index is not null: Expression(sort.Index); break;
                            case 1 when sort.Count is not null: Expression(sort.Count); break;
                            case 2 when sort.Comparison is not null: Expression(sort.Comparison); break;
                        }
                    break;
                case HirSequenceEqual equal: Expression(equal.Left); Expression(equal.Right); break;
                case HirSpanReverse reverse: Expression(reverse.Receiver); break;
                case HirSpanFill fill:
                    if (fill.ArgumentEvaluationOrder is { } fillOrder)
                    {
                        foreach (var position in fillOrder)
                            switch (position)
                            {
                                case 0: Expression(fill.Receiver); break;
                                case 1: Expression(fill.Value); break;
                                case 2: Expression(fill.StartIndex!); break;
                                case 3: Expression(fill.Count!); break;
                            }
                    }
                    else { Expression(fill.Receiver); Expression(fill.Value); }
                    break;
                case HirSpanCopy copy: Expression(copy.Receiver); Expression(copy.Target); break;
                case HirSpanToArray copy: Expression(copy.Receiver); break;
                case HirListGetRange copy:
                    Expression(copy.Receiver);
                    foreach (var position in copy.ArgumentEvaluationOrder) Expression(copy.Arguments[position]);
                    break;
                case HirListSlice copy: Expression(copy.Receiver); break;
                case HirNewArray array: Expression(array.Length); foreach (var value in array.Initializers) Expression(value); break;
                case HirStackAlloc stack: Expression(stack.Length); foreach (var value in stack.Initializers) Expression(value); break;
                case HirStringInterpolation text: foreach (var part in text.Parts) Expression(part); break;
                case HirConsoleWrite output:
                    Expression(output.Value);
                    if (output.IsError is { } stream) Expression(stream);
                    break;
                case HirStringFromUtf8 text: Expression(text.Bytes); break;
                case HirStringDiscriminant text: Expression(text.Input); break;
                case HirIsPattern pattern: Expression(pattern.Input); break;
                case HirVariantIsPattern pattern: Expression(pattern.Input); break;
                case HirPatternQuery query:
                    foreach (var local in query.Locals)
                        if (local.Initializer is not null)
                        {
                            aliases.TryAdd(local.Variable.Id, local.Initializer is HirBorrowArgument borrowed ? borrowed.Value : local.Initializer);
                            Expression(local.Initializer);
                        }
                    Expression(query.Test);
                    foreach (var binding in query.Bindings) Expression(binding.Value);
                    break;
                case HirObjectInitialization initialization:
                    aliases.Add(initialization.Receiver.Id, initialization.Creation);
                    Expression(initialization.Creation);
                    foreach (var operation in initialization.Operations) Statement(operation, returns[visiting.Id]);
                    break;
                case HirPropertyUpdate update:
                    if (update.Receiver is { } receiver) aliases.Add(receiver.Id, update.Target.Receiver!);
                    if (update.Target.Receiver is { } source) Expression(source);
                    foreach (var propertyIndex in update.Target.Indices) Expression(propertyIndex);
                    Expression(update.Previous.Initializer!); Expression(update.Update); Expression(update.Setter); break;
                case HirTuplePropertyTarget property:
                    if (property.Receiver is { } capturedReceiver) aliases.Add(capturedReceiver.Id, property.Target.Receiver!);
                    if (property.Target.Receiver is { } propertySource) Expression(propertySource);
                    foreach (var index in property.Indices)
                    {
                        // This snapshot ends inside the full expression; temporary owners
                        // remain alive until its setter call has finished.
                        if (index.Variable.Type.IsBorrowedValue) aliases.Add(index.Variable.Id, index.Initializer!);
                        Expression(index.Initializer!);
                    }
                    Expression(property.Setter); break;
                case HirDispose dispose: Expression(dispose.Value); break;
                case HirPropertyWrite write: Expression(write.Call); break;
                case HirDiscardAssignment discarded: Expression(discarded.Value); break;
                case HirAssign assign:
                    if (assign.Previous is { } previous) aliases.TryAdd(previous.Id, assign.Target);
                    if (assign.Target is HirField { IsConstructorTarget: true, Field.DeclaringType.IsRefLike: true } && assign.Type.IsBorrowedValue)
                        borrowedAssignments.Add((visiting, assign));
                    Expression(assign.Target); Expression(assign.Value); break;
                case HirIncrement increment: Expression(increment.Target); break;
                case HirTupleAssignment tuple:
                    foreach (var target in tuple.Targets.OfType<HirExpression>()) Expression(target);
                    Expression(tuple.Input.Initializer!);
                    foreach (var value in tuple.Values) Expression(value.Initializer!);
                    Expression(tuple.Result); break;
                case HirDeconstruction deconstruction:
                    foreach (var local in deconstruction.Locals) if (local.Initializer is not null) Expression(local.Initializer);
                    Expression(deconstruction.Call); Expression(deconstruction.Result); break;
                case HirTupleConvert tuple: Expression(tuple.Input); Expression(tuple.Result); break;
                case HirNullableDefault nullableDefault: Expression(nullableDefault.Receiver); Expression(nullableDefault.Fallback); break;
                case HirNullableUpdate update: Expression(update.Target); Expression(update.Value); break;
                case HirCoalesceAssign assign: Expression(assign.Target); Expression(assign.Value); break;
                case HirConditionalAccess access:
                    aliases.Add(access.Receiver.Id, access.Input);
                    Expression(access.Input); Expression(access.Access); break;
                case HirTupleComparison comparison:
                    foreach (var snapshot in comparison.Snapshots) Expression(snapshot.Initializer!);
                    Expression(comparison.Result); break;
                case HirLiftedOperation lifted:
                    foreach (var snapshot in lifted.Snapshots)
                    {
                        if (snapshot.Initializer is HirBorrowArgument borrowed) aliases.Add(snapshot.Variable.Id, borrowed.Value);
                        else if (snapshot.Variable.Type.IsBorrowedValue)
                        {
                            aliases.Add(snapshot.Variable.Id, snapshot.Initializer!);
                            views.Add(snapshot);
                        }
                        Expression(snapshot.Initializer!);
                    }
                    Expression(lifted.Result); break;
                case HirBinary binary: Expression(binary.Left); Expression(binary.Right); break;
                case HirUnary unary: Expression(unary.Operand); break;
                case HirConditionalReference choice: choices.Add(choice); Expression(choice.Condition); Expression(choice.WhenTrue); Expression(choice.WhenFalse); break;
                case HirConditional conditional:
                    if (conditional.Type.IsBorrowedValue) viewChoices.Add(conditional);
                    Expression(conditional.Condition); Expression(conditional.WhenTrue); Expression(conditional.WhenFalse); break;
                case HirVariantSwitch variantSelection:
                    if (variantSelection.Type.IsBorrowedValue) viewChoices.Add(variantSelection);
                    Expression(variantSelection.Input);
                    foreach (var arm in variantSelection.Arms)
                    {
                        if (arm.Guard is not null) Expression(arm.Guard);
                        Expression(arm.Value);
                    }
                    break;
                case HirSwitch selection:
                    if (selection.Type.IsBorrowedValue) viewChoices.Add(selection);
                    Expression(selection.Input);
                    aliases.TryAdd(selection.Variable.Id, selection.Input);
                    foreach (var arm in selection.Arms)
                    {
                        if (arm.Test is not null) Expression(arm.Test);
                        if (arm.Guard is not null) Expression(arm.Guard);
                        Expression(arm.Value);
                    }
                    break;
                case HirNewStruct created:
                    if (created.Constructor is not null) Expression(created.Constructor);
                    foreach (var field in created.Initializers) Expression(field.Value); break;
                case HirNewObject created:
                    if (created.Constructor is not null) Expression(created.Constructor);
                    foreach (var field in created.Initializers) Expression(field.Value); break;
            }
        }
    }

    private static IReadOnlyList<BorrowReturnSource> Normalize(IEnumerable<BorrowReturnSource> sources) => sources
        .Distinct(SourceComparer.Instance).Take(MaximumSources + 1).OrderBy(s => s.ParameterIndex)
        .ThenBy(s => string.Join('.', s.Fields.Select(f => f.Index)), StringComparer.Ordinal).ToArray();

    private sealed class SourceComparer : IEqualityComparer<BorrowReturnSource>
    {
        public static readonly SourceComparer Instance = new();
        public bool Equals(BorrowReturnSource? left, BorrowReturnSource? right) =>
            left is not null && right is not null && left.ParameterIndex == right.ParameterIndex && left.IsWholeSource == right.IsWholeSource && left.Fields.SequenceEqual(right.Fields);
        public int GetHashCode(BorrowReturnSource source)
        {
            var hash = new HashCode();
            hash.Add(source.ParameterIndex);
            hash.Add(source.IsWholeSource);
            foreach (var field in source.Fields) hash.Add(field);
            return hash.ToHashCode();
        }
    }
}
