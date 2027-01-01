using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private readonly Dictionary<ExpressionSyntax, DelegateTypeSymbol?> naturalFunctionArguments = [];

        private bool InferNaturalFunctionArguments(ExpressionSyntax expression, TypeSymbol pattern,
            IReadOnlyList<TypeParameterSymbol> parameters, Dictionary<TypeParameterSymbol, TypeSymbol> inferred)
        {
            var syntax = WithoutParentheses(expression);
            if (syntax is TupleExpressionSyntax tuple && pattern is NamedTypeSymbol { IsTuple: true } target &&
                tuple.Arguments.Count == target.Fields.Count)
                return tuple.Arguments.Zip(target.Fields).All(pair =>
                    InferNaturalFunctionArguments(pair.First.Expression, pair.Second.Type, parameters, inferred));
            if (pattern is not TypeParameterSymbol parameter || !parameters.Contains(parameter) || inferred.ContainsKey(parameter)) return true;
            if (!naturalFunctionArguments.TryGetValue(syntax, out var type))
            {
                type = syntax switch
                {
                    AnonymousFunctionExpressionSyntax lambda => NaturalLambdaType(lambda),
                    SimpleNameSyntax or MemberAccessExpressionSyntax when NeedsDelegateTarget(syntax) => NaturalMethodGroupType(syntax, reportErrors: false),
                    _ => null
                };
                naturalFunctionArguments.Add(syntax, type);
            }
            return type is null || InferTypeArguments(pattern, type, parameters, inferred);
        }
    }
}
