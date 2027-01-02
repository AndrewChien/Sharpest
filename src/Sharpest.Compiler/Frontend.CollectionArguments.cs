using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private readonly Dictionary<SpreadElementSyntax, TypeSymbol?> patternCollectionElements = [];

        private static TypeSymbol? CollectionArgumentElement(TypeSymbol type)
        {
            if (type is VariantTypeSymbol { IsNullable: true } nullable) type = nullable.ValueType;
            return type is ArrayTypeSymbol or ListTypeSymbol or SpanTypeSymbol ? ((SequenceTypeSymbol)type).ElementType : null;
        }

        private void InferCollectionArgumentElements(CollectionExpressionSyntax syntax, IEnumerable<TypeSymbol> targets,
            Dictionary<ExpressionSyntax, HirExpression> elements, HashSet<string> pending)
        {
            var types = targets.Select(CollectionArgumentElement).OfType<TypeSymbol>().Distinct().ToArray();
            if (types.Length == 0) return;
            foreach (var item in syntax.Elements)
            {
                var expression = item is ExpressionElementSyntax element ? element.Expression : ((SpreadElementSyntax)item).Expression;
                if (elements.ContainsKey(expression)) continue;
                var value = WithoutParentheses(expression);
                if (value is CollectionExpressionSyntax nested)
                {
                    InferCollectionArgumentElements(nested, types, elements, pending);
                    continue;
                }
                if (value is TupleExpressionSyntax tuple)
                {
                    InferConstructorTupleElements(tuple, types, elements, pending);
                    continue;
                }
                if (value is ConditionalExpressionSyntax conditional)
                {
                    if (InferConditionalArgument(conditional, elements, pending) is { } natural) elements.Add(expression, natural);
                    continue;
                }
                if (value is SwitchExpressionSyntax selection)
                {
                    InferSwitchArgument(selection, pending);
                    continue;
                }
                var shared = types.Length == 1 ? types[0] : null;
                if (value.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pending.Contains(id.Identifier.ValueText)) ||
                    shared is null && NeedsConstructorArgumentTarget(value, false, types)) continue;
                elements.Add(expression, BindExpression(expression, item is SpreadElementSyntax ? null : shared));
            }
        }

        private bool HasCollectionArgumentConversion(CollectionExpressionSyntax syntax, TypeSymbol target,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            if (CollectionArgumentElement(target) is not { } element) return false;
            return syntax.Elements.All(item => item switch
            {
                ExpressionElementSyntax value when WithoutParentheses(value.Expression) is CollectionExpressionSyntax nested =>
                    HasCollectionArgumentConversion(nested, element, elements),
                ExpressionElementSyntax value => HasSwitchOperandConversion(value.Expression, element, elements),
                SpreadElementSyntax spread when elements.TryGetValue(spread.Expression, out var source) =>
                    HasCollectionSpreadConversion(spread, source, target, element),
                _ => true
            });
        }

        private bool HasCollectionSpreadConversion(SpreadElementSyntax spread, HirExpression source, TypeSymbol target, TypeSymbol element)
        {
            var preserved = frontend.IsConcreteGenericFunction(function) && frontend.patternIterationExtensions.ContainsKey(spread);
            if (!preserved && source.Type is SequenceTypeSymbol sequence)
                return sequence.ElementType.IsCopy &&
                    (TupleArrayIdentity.Matches(sequence.ElementType, element) || NumericTypes.Implicit(sequence.ElementType, element));
            if (target is VariantTypeSymbol { IsNullable: true } nullable) target = nullable.ValueType;
            if (!preserved && source.Type is IteratorTypeSymbol iterator)
                return target is not SpanTypeSymbol && HasConstructorArgumentConversion(iterator.ElementType, element, null);
            if (target is SpanTypeSymbol || !preserved && !IsPatternIterationType(source.Type)) return false;
            if (!patternCollectionElements.TryGetValue(spread, out var current))
            {
                BindPatternIteration(spread, spread.Expression, source, value =>
                {
                    current = value.Type;
                    return new HirEmpty(value.Location);
                });
                patternCollectionElements.Add(spread, current);
            }
            return current is not null && HasConstructorArgumentConversion(current, element, null);
        }
    }
}
