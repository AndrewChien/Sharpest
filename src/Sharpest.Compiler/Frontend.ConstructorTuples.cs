using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static NamedTypeSymbol? ConstructorTupleTarget(TypeSymbol type) =>
            (type is VariantTypeSymbol { IsNullable: true } nullable ? nullable.ValueType : type) as NamedTypeSymbol is { IsTuple: true } tuple ? tuple : null;

        private void InferConstructorTupleElements(TupleExpressionSyntax syntax, IEnumerable<TypeSymbol> targets,
            Dictionary<ExpressionSyntax, HirExpression> elements, HashSet<string> pendingOutputs)
        {
            var tuples = targets.Select(ConstructorTupleTarget).OfType<NamedTypeSymbol>()
                .Where(tuple => tuple.Fields.Count == syntax.Arguments.Count).ToArray();
            if (tuples.Length == 0) return;
            for (int index = 0; index < syntax.Arguments.Count; index++)
            {
                var expression = syntax.Arguments[index].Expression;
                if (elements.ContainsKey(expression)) continue;
                var valueSyntax = WithoutParentheses(expression);
                var types = tuples.Select(tuple => tuple.Fields[index].Type).Distinct().ToArray();
                if (valueSyntax is ConditionalExpressionSyntax conditional)
                {
                    if (InferConditionalArgument(conditional, elements, pendingOutputs) is { } natural) elements.Add(expression, natural);
                    continue;
                }
                if (valueSyntax is SwitchExpressionSyntax selection)
                {
                    InferSwitchArgument(selection, pendingOutputs);
                    continue;
                }
                if (valueSyntax is TupleExpressionSyntax nested)
                {
                    InferConstructorTupleElements(nested, types, elements, pendingOutputs);
                    continue;
                }
                var shared = types.Length == 1 ? types[0] : null;
                if (expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pendingOutputs.Contains(id.Identifier.ValueText)) ||
                    shared is null && NeedsConstructorArgumentTarget(valueSyntax, false, types)) continue;
                elements.Add(expression, BindExpression(expression, shared));
            }
        }

        private bool HasConstructorTupleConversion(TupleExpressionSyntax syntax, TypeSymbol target,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            var tuple = ConstructorTupleTarget(target);
            if (tuple is null || tuple.Fields.Count != syntax.Arguments.Count) return false;
            return syntax.Arguments.Select((argument, index) =>
            {
                var type = tuple.Fields[index].Type;
                if (elements.TryGetValue(argument.Expression, out var input))
                    return HasConstructorArgumentConversion(input.Type, type, argument.Expression);
                return WithoutParentheses(argument.Expression) is TupleExpressionSyntax nested
                    ? HasConstructorTupleConversion(nested, type, elements)
                    : AcceptsContextualConstructorArgument(argument.Expression, type);
            }).All(matches => matches);
        }

        private HirExpression BindConstructorTupleExpression(ExpressionSyntax syntax, TypeSymbol? expected,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            if (elements.TryGetValue(syntax, out var input)) return ConvertExpression(input, syntax, expected);
            if (WithoutParentheses(syntax) is CollectionExpressionSyntax collection)
                return ConvertExpression(BindCollection(collection, expected, (element, type) => BindConstructorTupleExpression(element, type, elements)), syntax, expected);
            if (WithoutParentheses(syntax) is not TupleExpressionSyntax tuple) return BindExpression(syntax, expected);
            return ConvertExpression(BindTupleLiteral(tuple, expected,
                (element, type) => BindConstructorTupleExpression(element, type, elements)), syntax, expected);
        }

        // 2 is an unresolved contextual comparison, not a known tie.
        private int CompareConstructorConversions(ExpressionSyntax syntax, TypeSymbol left, TypeSymbol right, HirExpression? input,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            if (SameConstructorParameterType(left, right)) return 0;
            if (input is null && WithoutParentheses(syntax) is ConditionalExpressionSyntax choice)
            {
                if (!conditionalInputs.TryGetValue(choice, out var prepared)) return 2;
                input = prepared.Natural;
            }
            var operand = WithoutParentheses(syntax);
            if (input is null && operand is IdentifierNameSyntax or GenericNameSyntax or MemberAccessExpressionSyntax &&
                NeedsDelegateTarget(operand) && GetMethodGroupInput(operand) is { } methodGroup)
            {
                input = methodGroup.Value;
                if (input is null && methodGroup.Target is not null)
                {
                    var first = BetterConstructorTarget(left, right); var second = BetterConstructorTarget(right, left);
                    return first == second ? 0 : first ? 1 : -1;
                }
            }
            // An explicit return and identical input signatures give the body the same
            // context for both delegates; bind it once, after other arguments break a tie.
            if (input is null && operand is ParenthesizedLambdaExpressionSyntax { ReturnType: not null } &&
                (left as DelegateTypeSymbol ?? (left as VariantTypeSymbol)?.ValueType as DelegateTypeSymbol) is { } firstDelegate &&
                (right as DelegateTypeSymbol ?? (right as VariantTypeSymbol)?.ValueType as DelegateTypeSymbol) is { } secondDelegate &&
                SameMethodGroupSignature(firstDelegate.Invoke, secondDelegate))
            {
                var first = BetterConstructorTarget(left, right); var second = BetterConstructorTarget(right, left);
                return first == second ? 0 : first ? 1 : -1;
            }
            if (input is null && operand is AnonymousFunctionExpressionSyntax lambda)
                return CompareLambdaResultConversions(lambda, left, right);
            var switchSyntax = WithoutParentheses(syntax) as SwitchExpressionSyntax;
            if (switchSyntax is not null && !switchInputs.ContainsKey(switchSyntax)) return 2;
            var inputType = input?.Type ?? (switchSyntax is null ? null : switchInputs[switchSyntax].Natural);
            if (inputType is not null)
            {
                if (inputType == left) return 1;
                if (inputType == right) return -1;
            }
            else if (WithoutParentheses(syntax) is TupleExpressionSyntax tuple)
            {
                var first = ConstructorTupleTarget(left); var second = ConstructorTupleTarget(right);
                if (first is null || second is null || first.Fields.Count != tuple.Arguments.Count || second.Fields.Count != tuple.Arguments.Count)
                    return 2;
                bool better = false, worse = false;
                for (int index = 0; index < tuple.Arguments.Count; index++)
                {
                    var element = tuple.Arguments[index].Expression;
                    var comparison = CompareConstructorConversions(element, first.Fields[index].Type, second.Fields[index].Type,
                        elements.GetValueOrDefault(element), elements);
                    if (comparison == 2) return 2;
                    if (comparison == 1) better = true;
                    if (comparison == -1) worse = true;
                }
                if (better || worse) return better == worse ? 0 : better ? 1 : -1;
            }
            else if (WithoutParentheses(syntax) is not (ConditionalExpressionSyntax or SwitchExpressionSyntax) &&
                WithoutParentheses(syntax).Kind() is not (SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression))
                return 2;
            var forward = BetterConstructorTarget(left, right); var backward = BetterConstructorTarget(right, left);
            return forward == backward ? 0 : forward ? 1 : -1;
        }
    }
}
