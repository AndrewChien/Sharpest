using Microsoft.CodeAnalysis;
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
        => IsFrameworkName(method, name, "System.Runtime.CompilerServices", expected);

    private bool IsFrameworkName(SyntaxNode method, string name, string ns, string expected)
    {
        name = ExpandUsingNamespaceAlias(name, method);
        var global = name.StartsWith("global::", StringComparison.Ordinal);
        if (global) name = name[8..];
        var current = DeclaredNamespace(method);
        // A source type that shadows this BCL name must not gain compiler meaning.
        // Resolve enclosing namespace/type prefixes before accepting a short name.
        for (var scope = method.Parent is TypeDeclarationSyntax owner ? Join(current, owner.Identifier.ValueText) : current;
            !global && scope.Length > 0; scope = scope.Contains('.') ? scope[..scope.LastIndexOf('.')] : "")
            if (types.ContainsKey(Join(scope, name)) || expected is "MethodImpl" or "DllImport" or "StructLayout" or "MarshalAs" && types.ContainsKey(Join(scope, name + "Attribute")))
                return false;
        if (types.ContainsKey(name) || expected is "MethodImpl" or "DllImport" or "StructLayout" or "MarshalAs" && types.ContainsKey(name + "Attribute")) return false;
        if (name == ns + "." + expected) return true;
        if (global || name != expected) return false;
        return current == ns || ImportsNamespace(method, ns);
    }
}
