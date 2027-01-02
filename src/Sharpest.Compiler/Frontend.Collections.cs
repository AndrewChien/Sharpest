using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindCollection(CollectionExpressionSyntax syntax, TypeSymbol? expectedType, Func<ExpressionSyntax,TypeSymbol?,HirExpression>? bind = null)
        {
            bind ??= (expression, target) => BindExpression(expression, target);
            var location = SourceLocation.At(syntax);
            if (expectedType is VariantTypeSymbol { IsNullable: true } nullable) expectedType = nullable.ValueType;
            if (expectedType is not (ArrayTypeSymbol or ListTypeSymbol or SpanTypeSymbol))
            {
                diagnostics.Report("SHP3056", "集合表达式需要明确的数组、List 或 Span/ReadOnlySpan 目标类型。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var target = (SequenceTypeSymbol)expectedType;
            if (target is SpanTypeSymbol && !IsUnmanaged(target.ElementType))
                diagnostics.Report("SHP3056", "集合表达式的栈视图元素必须满足 unmanaged，不能包含拥有值或借用视图。", syntax);
            var elements = new List<HirCollectionElement>();
            var iterations = new Dictionary<int, HirStatement>();
            VariableSymbol? builder = null;
            foreach (var item in syntax.Elements)
            {
                if (item is ExpressionElementSyntax element)
                {
                    var value = bind(element.Expression, target.ElementType);
                    RequireType(value, target.ElementType, element);
                    if (target is SpanTypeSymbol { ReadOnly: true } && (IsScalar(target.ElementType) || IsNumeric(target.ElementType)) && value.Type == target.ElementType &&
                        Constant(element.Expression, !IsUnchecked(element.Expression)) is { } constant)
                        value = new HirConstant(NumericTypes.Convert(constant.Value, constant.Type, target.ElementType), target.ElementType, value.Location);
                    elements.Add(new(value, false));
                }
                else if (item is SpreadElementSyntax spread)
                {
                    var source = bind(spread.Expression, null);
                    var preserved = frontend.IsConcreteGenericFunction(function) && frontend.patternIterationExtensions.ContainsKey(spread);
                    if (source.Type == TypeSymbol.String && !preserved)
                    {
                        diagnostics.Report("SHP3024", "string 展开需要明确选择 UTF-16 输入或 AsBytes 视图，不能隐式把 UTF-8 字节当作 char。", spread);
                        continue;
                    }
                    if (preserved || source.Type is not SequenceTypeSymbol && IsCollectionIterationType(source.Type))
                    {
                        if (target is SpanTypeSymbol)
                        {
                            diagnostics.Report("SHP3056", "枚举展开需要数组或 List 目标；Span/ReadOnlySpan 不隐式回退到堆存储。", spread);
                            continue;
                        }
                        builder ??= new VariableSymbol(frontend.nextVariable++, "<collection>", frontend.ListOf(target.ElementType), location);
                        iterations.Add(elements.Count, BindCollectionIteration(spread, spread.Expression, source, new HirVariable(builder, location), current =>
                        {
                            var site = SourceLocation.At(spread);
                            var returnedMode = current is HirCall call ? call.Function.ReturnMode : ParameterMode.Value;
                            var mode = returnedMode != ParameterMode.Value && !current.Type.IsCopy ? ParameterMode.In : ParameterMode.Value;
                            var item = new VariableSymbol(frontend.nextVariable++, "<current>", current.Type, site, mode);
                            var initial = mode == ParameterMode.Value ? current : new HirBorrowArgument(current, mode, site);
                            var value = ConvertExpression(new HirVariable(item, site), spread.Expression, target.ElementType, "/spread/element");
                            RequireType(value, target.ElementType, spread);
                            return new HirBlock([
                                new HirDeclare(item, initial, site),
                                new HirExpressionStatement(new HirListAdd(new HirVariable(builder, site), value, site), site)
                            ], site);
                        }, preserved));
                        elements.Add(new(source, true));
                        continue;
                    }
                    if (source.Type is not SequenceTypeSymbol sequence)
                    {
                        diagnostics.Report("SHP3056", "展开来源需要数组、List、Span/ReadOnlySpan 或受支持的静态用户枚举模式。", spread);
                        continue;
                    }
                    if (!sequence.ElementType.IsCopy)
                        diagnostics.Report("SHP3056", "展开只复制 Copy 元素，不能隐式克隆拥有元素；请显式消费遍历。", spread);
                    if (sequence.ElementType != target.ElementType && !NumericTypes.Implicit(sequence.ElementType, target.ElementType))
                        diagnostics.Report("SHP1004", "展开元素类型必须相同，或具有受支持的隐式数值转换。", spread);
                    elements.Add(new(new HirView(frontend.SpanOf(sequence.ElementType, true), source, null, null, SourceLocation.At(spread)), true));
                }
            }
            if (builder is not null) return BindPatternCollection(target, builder, elements, iterations, location);
            if (elements.Any(element => element.Spread)) return new HirCollection(target, elements, location);
            var values = elements.Select(element => element.Value).ToArray();
            if (target is SpanTypeSymbol readonlyView && StaticViewData.Create(readonlyView, values, location) is { } staticView) return staticView;
            var length = new HirConstant(values.Length, TypeSymbol.Int, location);
            return target switch
            {
                ArrayTypeSymbol array => new HirNewArray(array, length, values, location),
                ListTypeSymbol list => new HirNewList(list, length, location) { Initializers = values },
                SpanTypeSymbol span when values.Length == 0 => new HirEmptyView(span, location),
                SpanTypeSymbol span => new HirStackAlloc(span, length, values, location),
                _ => throw new InvalidOperationException()
            };
        }

        private HirExpression BindPatternCollection(SequenceTypeSymbol target, VariableSymbol builder,
            IReadOnlyList<HirCollectionElement> elements, Dictionary<int, HirStatement> iterations, SourceLocation location)
        {
            var receiver = new HirVariable(builder, location);
            var operations = new List<HirStatement>();
            var views = new List<VariableSymbol>();
            for (var i = 0; i < elements.Count; i++)
            {
                if (iterations.TryGetValue(i, out var iteration))
                {
                    operations.Add(iteration);
                    continue;
                }
                var element = elements[i];
                var site = element.Value.Location;
                if (!element.Spread)
                {
                    operations.Add(new HirExpressionStatement(new HirListAdd(receiver, element.Value, site), site));
                    continue;
                }
                var view = new VariableSymbol(frontend.nextVariable++, "<spread>", element.Value.Type, site);
                operations.Add(new HirDeclare(view, KeepSource(element.Value), site));
                views.Add(view);
                var source = new HirVariable(view, site);
                var type = ((SequenceTypeSymbol)source.Type).ElementType;
                if (type == target.ElementType)
                    operations.Add(new HirExpressionStatement(new HirListAddRange(receiver, source, false, site), site));
                else
                {
                    var item = new VariableSymbol(frontend.nextVariable++, "<element>", type, site);
                    var converted = ConvertScalar(new HirVariable(item, site), target.ElementType, site);
                    operations.Add(new HirForEach(item, source,
                        new HirExpressionStatement(new HirListAdd(receiver, converted, site), site), site));
                }
            }
            // Keep the existing continuous-spread loans alive through later items.
            foreach (var view in views)
                operations.Add(new HirExpressionStatement(new HirArrayLength(new HirVariable(view, view.Location), view.Location), view.Location));
            var list = (ListTypeSymbol)builder.Type;
            if (target is ListTypeSymbol)
                operations.Add(new HirExpressionStatement(new HirListSetCapacity(receiver, new HirArrayLength(receiver, location), location), location));
            HirExpression result = new HirObjectInitialization(new HirNewList(list, new HirConstant(0, TypeSymbol.Int, location), location), builder, operations, location);
            return target is ArrayTypeSymbol array ? new HirIntoArray(array, result, location) : result;

            HirExpression KeepSource(HirExpression value)
            {
                // Private view declarations must not shorten temporary owners to
                // a statement; keep those roots until this whole initializer ends.
                if (value is HirView view) return view with { Receiver = KeepSource(view.Receiver) };
                if (value is HirRange range) return range with { Receiver = KeepSource(range.Receiver) };
                if (value is HirField field) return field with { Receiver = KeepSource(field.Receiver) };
                if (value is HirIndex index) return index with { Receiver = KeepSource(index.Receiver) };
                if (value.Type.IsBorrowedValue || value.Type.IsCopy || IsBorrowPlace(value)) return value;
                var owner = new VariableSymbol(frontend.nextVariable++, "<spreadSource>", value.Type, value.Location);
                operations.Add(new HirDeclare(owner, value, value.Location));
                return new HirVariable(owner, value.Location);
            }
        }
    }
}
