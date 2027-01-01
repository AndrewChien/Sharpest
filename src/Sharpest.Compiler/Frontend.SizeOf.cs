using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private HirConstant? SizeOfConstant(SizeOfExpressionSyntax syntax, string container)
    {
        if (syntax.Type is PredefinedTypeSyntax) return ScalarPatterns.Constant(syntax);
        // A substituted T must retain the nonconstant semantics of sizeof(T),
        // even when a particular instantiation uses a primitive type.
        if (syntax.Type is IdentifierNameSyntax name && activeTypeArguments?.ContainsKey(name.Identifier.ValueText) == true)
            return null;
        var type = ResolveType(syntax.Type.ToString(), container, syntax.Type);
        if (type is EnumTypeSymbol enumeration) CheckEnumAccess(enumeration, container, syntax.Type);
        return IntegerTypes.IsInteger(type) && !IntegerTypes.IsNative(type) || type == TypeSymbol.Bool || type is EnumTypeSymbol
            ? new(TargetLayout.Get(type!).Size, TypeSymbol.Int, SourceLocation.At(syntax)) : null;
    }

    private static bool IsUnsafeContext(SyntaxNode syntax) => syntax.Ancestors().Any(node =>
        node is UnsafeStatementSyntax || (node switch
        {
            TypeDeclarationSyntax type => type.Modifiers,
            BaseMethodDeclarationSyntax method => method.Modifiers,
            BasePropertyDeclarationSyntax property => property.Modifiers,
            LocalFunctionStatementSyntax local => local.Modifiers,
            _ => default
        }).Any(SyntaxKind.UnsafeKeyword));

    private sealed partial class BodyBinder
    {
        private HirExpression BindSizeOf(SizeOfExpressionSyntax syntax)
        {
            if (frontend.SizeOfConstant(syntax, function.Container) is { } constant) return constant;
            var type = frontend.BindType(syntax.Type, false, function.Container);
            if (!IsUnsafeContext(syntax))
                diagnostics.Report("SHP3067", "基本类型和枚举之外的 sizeof 查询需要 unsafe 块或声明。", syntax);
            if (type is NamedTypeSymbol { IsStatic: true } or NamedTypeSymbol { IsInterface: true })
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            return new HirSizeOf(type, SourceLocation.At(syntax));
        }
    }
}
