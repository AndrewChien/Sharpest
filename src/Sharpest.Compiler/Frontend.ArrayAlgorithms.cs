using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Only declarations from the embedded facade carry the implicit borrow contract.
    private readonly HashSet<MethodDeclarationSyntax> arrayAlgorithmDeclarations = new(ReferenceEqualityComparer.Instance);

    private MethodDeclarationSyntax? ArrayAlgorithmDeclaration(FunctionSymbol target) =>
        genericMethods.TryGetValue(target.GenericTemplate ?? target, out var definition) &&
        definition.Syntax is MethodDeclarationSyntax syntax && arrayAlgorithmDeclarations.Contains(syntax) ? syntax : null;

    private bool IsArrayAlgorithm(FunctionSymbol target, string? name = null) =>
        ArrayAlgorithmDeclaration(target) is { } syntax && (name is null || syntax.Identifier.ValueText == name);

    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayAlgorithm(FunctionSymbol target, InvocationExpressionSyntax syntax,
            int[]? order, Dictionary<int, HirExpression>? inferredValues, Dictionary<ExpressionSyntax, HirExpression>? tupleElements)
        {
            var name = frontend.ArrayAlgorithmDeclaration(target)!.Identifier.ValueText;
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
                if (position == 0 && name is not ("BinarySearch" or "IndexOf" or "LastIndexOf" or "ConvertAll" or "ForEach" or "Copy") && ArrayPredicateKind(name) is null && IsReadOnlyPlace(value))
                    diagnostics.Report("SHP3006", $"Array.{name} 的目标数组必须可写。", supplied[index]);
                arguments[position] = value;
            }
            return name switch
            {
                "Sort" => BindArraySort(arguments, order, syntax),
                "BinarySearch" => BindArrayBinarySearch(arguments, order, syntax),
                "Fill" => BindArrayFill(arguments, order, syntax),
                "Clear" => BindArrayClear(arguments, order, syntax),
                "Copy" => BindArrayCopy(arguments, order, syntax),
                "ConvertAll" => BindArrayConvertAll(arguments, order, (ArrayTypeSymbol)target.ReturnType, syntax),
                "ForEach" => BindArrayForEach(arguments, order, syntax),
                "IndexOf" or "LastIndexOf" => BindArrayIndexSearch(arguments, order, syntax, name == "LastIndexOf"),
                _ when ArrayPredicateKind(name) is { } kind => BindArrayPredicateQuery(arguments, order, syntax, kind),
                _ => new HirArrayReverse(arguments, order, SourceLocation.At(syntax))
            };
        }
    }
}
