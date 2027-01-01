using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private bool HasPublicDefaultConstructor(TypeSymbol type) => type switch
    {
        TypeParameterSymbol parameter => parameter.CanConstruct,
        NamedTypeSymbol { IsStruct: true, IsRefLike: false } => true,
        NamedTypeSymbol { IsStatic: false, IsInterface: false } named => HasClassConstructor(named),
        ListTypeSymbol or EnumTypeSymbol => true,
        VariantTypeSymbol { IsNullable: true } nullable => IsConstructorValueType(nullable.ValueType),
        _ => IsConstructorValueType(type)
    };

    private static bool IsConstructorValueType(TypeSymbol type) =>
        type == TypeSymbol.Int || type == TypeSymbol.Byte || type == TypeSymbol.Char || type == TypeSymbol.Bool ||
        type is EnumTypeSymbol or NamedTypeSymbol { IsStruct: true, IsRefLike: false } or
            TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged };

    private bool HasClassConstructor(NamedTypeSymbol type)
    {
        // Check the declaration shape even before constructors have been bound.
        // Internal/private or optional-argument constructors do not satisfy new().
        var syntax = typeDeclarations.FirstOrDefault(declaration => declaration.Symbol == (type.GenericDefinition ?? type)).Syntax;
        if (syntax is null) return false;
        var declared = syntax.Members.OfType<ConstructorDeclarationSyntax>().ToArray();
        return declared.Length == 0 || declared.Any(constructor => constructor.ParameterList.Parameters.Count == 0 &&
            constructor.Modifiers.Any(SyntaxKind.PublicKeyword));
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindTypeParameterConstruction(TypeParameterSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            if (!type.CanConstruct)
                diagnostics.Report("SHP3038", $"构造类型参数 {type} 需要 new()、struct 或 unmanaged 约束。", syntax);
            if (arguments is { Arguments.Count: > 0 } || initializer is { Expressions.Count: > 0 })
                diagnostics.Report("SHP3038", "类型参数构造只支持零实参及空初始化器。", syntax);
            // This value exists only during open-template safety analysis. Concrete
            // bodies are rebound from source and select the real constructor; it
            // does not claim that a constructed T has the value default(T).
            return new HirDefault(type, SourceLocation.At(syntax));
        }
    }
}
