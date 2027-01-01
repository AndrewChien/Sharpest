using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<string, UsingDirectiveSyntax> globalNamespaceImports = new(StringComparer.Ordinal);

    private void CollectGlobalImports(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var root in roots)
        {
            var ordinarySeen = false;
            foreach (var directive in root.Usings)
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.None)) { ordinarySeen = true; continue; }
                if (ordinarySeen) diagnostics.Report("SHP1004", "global using 必须位于本文件的普通 using 之前。", directive);
                if (directive.Alias is null && directive.StaticKeyword.IsKind(SyntaxKind.None) && directive.Name is { } name)
                    globalNamespaceImports.TryAdd(WithoutGlobal(name.ToString()), directive);
            }
        }
    }

    private void ValidateGlobalImports()
    {
        foreach (var (name, directive) in globalNamespaceImports)
            if (!nameOfNamespaces.Contains(name))
                diagnostics.Report(types.ContainsKey(name) ? "SHP1004" : "SHP1002",
                    "global using 需要源码或已有内建命名空间，不能导入类型或未解析名称。", directive);
    }

    private static string WithoutGlobal(string name) => name.StartsWith("global::", StringComparison.Ordinal) ? name[8..] : name;

    private static string DeclaredNamespace(SyntaxNode node) => string.Join(".", node.AncestorsAndSelf()
        .OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(ns => ns.Name.ToString()));

    private static IEnumerable<(string Prefix, SyntaxNode? Declaration)> NamespaceScopes(SyntaxNode context)
    {
        var declarations = context.AncestorsAndSelf().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
        var prefix = DeclaredNamespace(context);
        while (prefix.Length != 0)
        {
            yield return (prefix, declarations.FirstOrDefault(ns => DeclaredNamespace(ns) == prefix));
            var separator = prefix.LastIndexOf('.');
            prefix = separator < 0 ? "" : prefix[..separator];
        }
        yield return ("", context.SyntaxTree.GetRoot() as CompilationUnitSyntax);
    }

    private IEnumerable<string> NamespaceImports(SyntaxNode? declaration, string prefix)
    {
        if (prefix.Length == 0)
            foreach (var import in globalNamespaceImports.Keys) yield return import;
        var directives = declaration switch
        {
            CompilationUnitSyntax root => root.Usings,
            BaseNamespaceDeclarationSyntax ns => ns.Usings,
            _ => default
        };
        foreach (var directive in directives)
        {
            if (!directive.GlobalKeyword.IsKind(SyntaxKind.None) || directive.Name is null) continue;
            var name = directive.Name.ToString();
            if (name.StartsWith("global::", StringComparison.Ordinal)) { yield return name[8..]; continue; }
            var scope = prefix;
            while (true)
            {
                var qualified = Join(scope, name);
                if (nameOfNamespaces.Contains(qualified)) { yield return qualified; break; }
                var separator = scope.LastIndexOf('.');
                if (scope.Length == 0) { yield return name; break; }
                scope = separator < 0 ? "" : scope[..separator];
            }
        }
    }

    private bool ImportsNamespace(SyntaxNode context, string name) => NamespaceScopes(context)
        .Any(scope => NamespaceImports(scope.Declaration, scope.Prefix).Contains(name));
}
