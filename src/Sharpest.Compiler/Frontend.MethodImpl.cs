using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private bool IsMethodImplAttribute(MethodDeclarationSyntax method, string name) =>
        IsCompilerServicesName(method, name, "MethodImpl") || IsCompilerServicesName(method, name, "MethodImplAttribute");

    private bool IsNoInliningOption(MethodDeclarationSyntax method, ExpressionSyntax expression) =>
        expression is MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: "NoInlining" } } member &&
        IsCompilerServicesName(method, member.Expression.ToString(), "MethodImplOptions");

    private bool IsCompilerServicesName(MethodDeclarationSyntax method, string name, string expected)
    {
        const string ns = "System.Runtime.CompilerServices";
        var global = name.StartsWith("global::", StringComparison.Ordinal);
        if (global) name = name[8..];
        var current = string.Join(".", method.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse().Select(n => n.Name.ToString()));
        // A source type that shadows this BCL name must not gain compiler meaning.
        // Resolve enclosing namespace/type prefixes before accepting a short name.
        for (var scope = method.Parent is TypeDeclarationSyntax owner ? Join(current, owner.Identifier.ValueText) : current;
            !global && scope.Length > 0; scope = scope.Contains('.') ? scope[..scope.LastIndexOf('.')] : "")
            if (types.ContainsKey(Join(scope, name)) || expected == "MethodImpl" && types.ContainsKey(Join(scope, name + "Attribute")))
                return false;
        if (types.ContainsKey(name) || expected == "MethodImpl" && types.ContainsKey(name + "Attribute")) return false;
        if (name == ns + "." + expected) return true;
        if (global || name != expected) return false;
        return current == ns || method.Ancestors().Any(node => node switch
        {
            CompilationUnitSyntax root => root.Usings.Any(u => u.Name?.ToString() == ns),
            BaseNamespaceDeclarationSyntax space => space.Usings.Any(u => u.Name?.ToString() == ns),
            _ => false
        });
    }
}
