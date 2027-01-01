using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Only declarations from the embedded facade carry the implicit borrow contract.
    private readonly HashSet<MethodDeclarationSyntax> arrayAlgorithmDeclarations = new(ReferenceEqualityComparer.Instance);

    private bool IsArrayAlgorithm(FunctionSymbol target, string? name = null) =>
        genericMethods.TryGetValue(target.GenericTemplate ?? target, out var definition) &&
        definition.Syntax is MethodDeclarationSyntax syntax && arrayAlgorithmDeclarations.Contains(syntax) && (name is null || syntax.Identifier.ValueText == name);

    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayAlgorithm(FunctionSymbol target, InvocationExpressionSyntax syntax,
            int[]? order, Dictionary<int, HirExpression>? inferredValues, Dictionary<ExpressionSyntax, HirExpression>? tupleElements)
        {
            var sort = frontend.IsArrayAlgorithm(target, "Sort");
            var name = sort ? "Sort" : "Reverse";
            var supplied = syntax.ArgumentList.Arguments;
            var arguments = new HirExpression[supplied.Count];
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                var argument = supplied[index];
                var parameter = target.Parameters[position];
                var input = inferredValues?.GetValueOrDefault(index);
                if (input is null && tupleElements is not null && argument.RefKindKeyword.IsKind(SyntaxKind.None) &&
                    WithoutParentheses(argument.Expression) is TupleExpressionSyntax or CollectionExpressionSyntax)
                    input = BindConstructorTupleExpression(argument.Expression, parameter.Type, tupleElements);
                var value = BindCallArgument(argument, parameter, input);
                if (position == 0 && IsReadOnlyPlace(value))
                    diagnostics.Report("SHP3006", $"Array.{name} 的目标数组必须可写。", supplied[index]);
                arguments[position] = value;
            }
            return sort ? BindArraySort(arguments, order, syntax)
                : new HirArrayReverse(arguments, order, SourceLocation.At(syntax));
        }
    }
}
