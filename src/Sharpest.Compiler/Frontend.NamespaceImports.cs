using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<UsingDirectiveSyntax> globalNamespaceImports = [];
    private readonly Dictionary<UsingDirectiveSyntax, string?> namespaceImportTargets = [];

    private void CollectGlobalImports(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var root in roots)
        {
            var ordinarySeen = false;
            foreach (var directive in root.Usings)
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.None)) { ordinarySeen = true; continue; }
                if (ordinarySeen) diagnostics.Report("SHP1004", "global using 必须位于本文件的普通 using 之前。", directive);
                if (directive.Alias is null && directive.StaticKeyword.IsKind(SyntaxKind.None))
                    globalNamespaceImports.Add(directive);
            }
        }
    }

    private void ValidateNamespaceImports(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var directive in roots.SelectMany(root => root.DescendantNodes().OfType<UsingDirectiveSyntax>())
            .Where(d => d.Alias is null && d.StaticKeyword.IsKind(SyntaxKind.None))) BindNamespaceImport(directive);
    }

    private string? BindNamespaceImport(UsingDirectiveSyntax directive)
    {
        if (namespaceImportTargets.TryGetValue(directive, out var existing)) return existing;
        var syntax = directive.NamespaceOrType;
        if (syntax is not NameSyntax nameSyntax)
        {
            diagnostics.Report("SHP1004", "using 需要命名空间名称，不能导入类型语法。", directive);
            namespaceImportTargets[directive] = null;
            return null;
        }
        var name = NamespaceName(nameSyntax);
        var generic = syntax.DescendantNodesAndSelf().OfType<GenericNameSyntax>().Any();
        var target = generic ? null : ResolveNamespaceName(name, syntax);
        if (target is null)
            diagnostics.Report(generic || ResolveType(name, DeclaredNamespace(directive), syntax) is not null ? "SHP1004" : "SHP1002",
                "using 需要源码或已有内建命名空间，不能导入类型或未解析名称；请检查拼写及是否传入声明所在的 .sp 文件。", directive);
        namespaceImportTargets[directive] = target;
        return target;
    }

    private static string NamespaceName(NameSyntax syntax) => syntax switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText,
        QualifiedNameSyntax name => NamespaceName(name.Left) + "." + NamespaceName(name.Right),
        AliasQualifiedNameSyntax name =>
            (name.Alias.Identifier.ValueText == "global" && name.Alias.Identifier.Text != "global" ? "@global" : name.Alias.Identifier.ValueText) +
                "::" + NamespaceName(name.Name),
        _ => syntax.ToString()
    };

    private static string DeclaredNamespace(SyntaxNode node) => string.Join(".", node.AncestorsAndSelf()
        .OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(ns => NamespaceName(ns.Name)));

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
            foreach (var directive in globalNamespaceImports)
                if (BindNamespaceImport(directive) is { } import) yield return import;
        var directives = declaration switch
        {
            CompilationUnitSyntax root => root.Usings,
            BaseNamespaceDeclarationSyntax ns => ns.Usings,
            _ => default
        };
        foreach (var directive in directives)
        {
            if (directive.Alias is not null || !directive.StaticKeyword.IsKind(SyntaxKind.None) ||
                !directive.GlobalKeyword.IsKind(SyntaxKind.None) || directive.Name is null) continue;
            if (BindNamespaceImport(directive) is { } import) yield return import;
        }
    }

    private bool ImportsNamespace(SyntaxNode context, string name) => NamespaceScopes(context)
        .Any(scope => NamespaceImports(scope.Declaration, scope.Prefix).Contains(name));
}
