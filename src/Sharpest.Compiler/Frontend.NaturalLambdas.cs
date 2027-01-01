using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private DelegateTypeSymbol? NaturalLambdaType(AnonymousFunctionExpressionSyntax syntax)
        {
            if (AnonymousParameters(syntax) is not { } supplied) return null;
            if (supplied.Length > 16 || supplied.Any(parameter => parameter.Type is null ||
                parameter.Modifiers.Count(modifier => !modifier.IsKind(SyntaxKind.ScopedKeyword)) > 1 || parameter.Modifiers.Any(modifier => !modifier.IsKind(SyntaxKind.InKeyword) &&
                    !modifier.IsKind(SyntaxKind.RefKeyword) && !modifier.IsKind(SyntaxKind.OutKeyword) && !modifier.IsKind(SyntaxKind.ParamsKeyword) && !modifier.IsKind(SyntaxKind.ScopedKeyword)) || parameter.AttributeLists.Count != 0) ||
                !MatchesLambdaReturnMode(syntax, ParameterMode.Value)) return null;
            var parameters = supplied.Select(parameter => new VariableSymbol(-1, parameter.Identifier.ValueText,
                frontend.BindType(parameter.Type!, false, function.Container), SourceLocation.At(parameter), DelegateParameterMode(parameter)) { IsParams = parameter.Modifiers.Any(SyntaxKind.ParamsKeyword), IsScoped = IsScopedParameter(parameter, DelegateParameterMode(parameter)) }).ToArray();
            if (parameters.Any(parameter => parameter.Type.IsBorrowedValue && parameter.Mode != ParameterMode.Value)) return null;
            var defaults = GetLambdaDefaults(syntax, supplied, parameters);
            TypeSymbol? result;
            if (syntax is ParenthesizedLambdaExpressionSyntax { ReturnType: { } returnType })
                result = frontend.BindType(returnType, true, function.Container);
            else
            {
                if (!lambdaInputs.ContainsKey(syntax))
                    PrepareLambdaInput(syntax, [new FunctionSymbol(-1, "<natural-lambda>", function.Container,
                        TypeSymbol.Void, parameters, SourceLocation.At(syntax))]);
                result = lambdaInputs.TryGetValue(syntax, out var input) ? input.Binder.InferLambdaReturnType(input) : null;
            }
            if (result is null || result.IsBorrowedValue) return null;
            return frontend.NaturalDelegate(parameters, result, SourceLocation.At(syntax), defaults);
        }
    }
}
