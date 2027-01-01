using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private DelegateTypeSymbol? NaturalLambdaType(LambdaExpressionSyntax syntax)
        {
            var supplied = syntax is SimpleLambdaExpressionSyntax simple ? [simple.Parameter]
                : ((ParenthesizedLambdaExpressionSyntax)syntax).ParameterList.Parameters.ToArray();
            if (supplied.Length > 16 || supplied.Any(parameter => parameter.Type is null || parameter.Default is not null ||
                parameter.Modifiers.Count != 0 || parameter.AttributeLists.Count != 0) ||
                !MatchesLambdaReturnMode(syntax, ParameterMode.Value)) return null;
            var parameters = supplied.Select(parameter => new VariableSymbol(-1, parameter.Identifier.ValueText,
                frontend.BindType(parameter.Type!, false, function.Container), SourceLocation.At(parameter))).ToArray();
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
            var arguments = parameters.Select(parameter => parameter.Type).ToArray();
            return frontend.BuiltinDelegate(result == TypeSymbol.Void,
                result == TypeSymbol.Void ? arguments : [..arguments, result], SourceLocation.At(syntax));
        }
    }
}
