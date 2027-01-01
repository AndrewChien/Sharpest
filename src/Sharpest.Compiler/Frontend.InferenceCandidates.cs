using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private bool HasKnownInferenceInputs(MethodInference candidate, InvocationExpressionSyntax invocation,
            Dictionary<int, HirExpression> inputs, Dictionary<ExpressionSyntax, HirExpression> elements, HirExpression? extensionReceiver)
        {
            if (candidate.Definition is { } definition && !frontend.CheckGenericArguments(definition.Parameters,
                definition.Parameters.Select(parameter => candidate.Types.GetValueOrDefault(parameter) ?? parameter).ToArray(),
                candidate.Shape.Function.FullName, invocation, reportErrors: false,
                unfixedParameters: definition.Parameters.Where(parameter => !candidate.Types.ContainsKey(parameter)).ToHashSet())) return false;

            if (extensionReceiver is not null)
            {
                var parameter = candidate.Shape.Parameter(-1);
                if (Known(parameter.Type) && !HasConstructorArgumentConversion(extensionReceiver.Type,
                    frontend.SubstituteType(parameter.Type, candidate.Types, invocation), null, parameter.Mode != ParameterMode.Value)) return false;
            }
            var supplied = invocation.ArgumentList.Arguments;
            return supplied.Select((argument, index) => Accepts(argument.Expression, candidate.Shape.Parameter(index).Type,
                inputs.GetValueOrDefault(index), !argument.RefKindKeyword.IsKind(SyntaxKind.None))).All(matches => matches);

            bool Known(TypeSymbol type) => candidate.Definition is not { } generic || InferenceParameters(type)
                .All(parameter => !generic.Parameters.Contains(parameter) || candidate.Types.ContainsKey(parameter));

            bool Accepts(ExpressionSyntax expression, TypeSymbol pattern, HirExpression? value = null, bool reference = false)
            {
                if (value is not null)
                    return !Known(pattern) || HasConstructorArgumentConversion(value.Type,
                        frontend.SubstituteType(pattern, candidate.Types, expression), expression, reference);
                var syntax = WithoutParentheses(expression);
                if (syntax is TupleExpressionSyntax tuple && ConstructorTupleTarget(pattern) is { } target)
                    return tuple.Arguments.Count == target.Fields.Count && tuple.Arguments.Select((argument, index) =>
                        Accepts(argument.Expression, target.Fields[index].Type, elements.GetValueOrDefault(argument.Expression))).All(matches => matches);
                return !Known(pattern) || AcceptsContextualConstructorArgument(expression,
                    frontend.SubstituteType(pattern, candidate.Types, expression));
            }
        }
    }
}
