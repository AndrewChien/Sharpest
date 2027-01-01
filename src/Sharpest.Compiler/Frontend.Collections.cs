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
                    if (source.Type == TypeSymbol.String)
                    {
                        diagnostics.Report("SHP3024", "string 展开需要明确选择 UTF-16 输入或 AsBytes 视图，不能隐式把 UTF-8 字节当作 char。", spread);
                        continue;
                    }
                    if (source.Type is not SequenceTypeSymbol sequence)
                    {
                        diagnostics.Report("SHP3056", "展开来源需要数组、List 或 Span/ReadOnlySpan；不隐式枚举 string 或用户类型。", spread);
                        continue;
                    }
                    if (!sequence.ElementType.IsCopy)
                        diagnostics.Report("SHP3056", "展开只复制 Copy 元素，不能隐式克隆拥有元素；请显式消费遍历。", spread);
                    if (sequence.ElementType != target.ElementType && !NumericTypes.Implicit(sequence.ElementType, target.ElementType))
                        diagnostics.Report("SHP1004", "展开元素类型必须相同，或具有受支持的隐式数值转换。", spread);
                    elements.Add(new(new HirView(frontend.SpanOf(sequence.ElementType, true), source, null, null, SourceLocation.At(spread)), true));
                }
            }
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
    }
}
