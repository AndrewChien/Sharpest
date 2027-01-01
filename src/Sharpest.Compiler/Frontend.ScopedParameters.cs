using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static bool IsScopedParameter(ParameterSyntax syntax, ParameterMode mode) =>
        mode == ParameterMode.Out || syntax.Modifiers.Any(SyntaxKind.ScopedKeyword);

    private bool BindScopedModifier(ParameterSyntax syntax, TypeSymbol type, ParameterMode mode)
    {
        var scoped = syntax.Modifiers.Where(modifier => modifier.IsKind(SyntaxKind.ScopedKeyword)).ToArray();
        if (scoped.Length != 0 && (scoped.Length != 1 || syntax.Type is null ||
            mode == ParameterMode.Value && !type.IsBorrowedValue || syntax.Modifiers.Any(SyntaxKind.ParamsKeyword) ||
            syntax.Modifiers.Any(modifier => modifier.SpanStart < scoped[0].SpanStart &&
                modifier.Kind() is SyntaxKind.InKeyword or SyntaxKind.RefKeyword or SyntaxKind.OutKeyword)))
            diagnostics.Report("SHP3069", "scoped 需要按值借用类型或 in/ref/out 形参，并位于引用修饰符之前。", syntax);
        return IsScopedParameter(syntax, mode);
    }

    private static bool CompatibleParameterScopes(FunctionSymbol implementation, FunctionSymbol contract) =>
        implementation.Parameters.Count == contract.Parameters.Count && implementation.Parameters.Zip(contract.Parameters)
            .All(pair => !pair.Second.IsScoped || pair.First.IsScoped);

    private sealed partial class BodyBinder
    {
        private static bool LambdaParameterScope(ParameterSyntax syntax, VariableSymbol expected) =>
            syntax.Type is null ? expected.IsScoped : IsScopedParameter(syntax, expected.Mode);
    }
}
