using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static ParameterSyntax[]? AnonymousParameters(AnonymousFunctionExpressionSyntax syntax) => syntax switch
        {
            SimpleLambdaExpressionSyntax simple => [simple.Parameter],
            ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.ToArray(),
            AnonymousMethodExpressionSyntax method => method.ParameterList?.Parameters.ToArray(),
            _ => throw new InvalidOperationException("Unknown anonymous function syntax.")
        };

        private BodyBinder CreateAnonymousBinder(FunctionSymbol symbol, int floor, AnonymousFunctionExpressionSyntax syntax)
        {
            var binder = new BodyBinder(frontend, diagnostics, symbol)
            {
                captureFloor = floor, scope = new Scope(scope),
                staticFunctionCaptureScope = syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ? scope : staticFunctionCaptureScope
            };
            foreach (var (variable, value) in localConstants) binder.localConstants.Add(variable, value);
            return binder;
        }
    }
}
