using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record UsingAliasTarget(TypeSymbol? Type = null, string? Namespace = null);
    private readonly Dictionary<string, UsingDirectiveSyntax> globalUsingAliases = new(StringComparer.Ordinal);
    private readonly Dictionary<UsingDirectiveSyntax, UsingAliasTarget> usingAliasTargets = [];

    private void CollectUsingAliases(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var directive in roots.SelectMany(root => root.Usings).Where(d => d.Alias is not null &&
            !d.GlobalKeyword.IsKind(SyntaxKind.None)))
            if (!globalUsingAliases.TryAdd(directive.Alias!.Name.Identifier.ValueText, directive))
                diagnostics.Report("SHP1003", "重复的全局 using 别名。", directive);
        foreach (var scope in roots.SelectMany(root => root.DescendantNodesAndSelf()
            .Where(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)))
        {
            var names = scope is CompilationUnitSyntax ? globalUsingAliases.Keys.ToHashSet(StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
            foreach (var directive in UsingDirectives(scope).Where(d => d.Alias is not null && d.GlobalKeyword.IsKind(SyntaxKind.None)))
                if (!names.Add(directive.Alias!.Name.Identifier.ValueText))
                    diagnostics.Report("SHP1003", "同一作用域中的 using 别名不能重名。", directive);
        }
    }

    private void ValidateUsingAliases(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var directive in roots.SelectMany(root => root.DescendantNodes().OfType<UsingDirectiveSyntax>()).Where(d => d.Alias is not null))
            BindUsingAlias(directive);
    }

    private UsingAliasTarget BindUsingAlias(UsingDirectiveSyntax directive)
    {
        if (usingAliasTargets.TryGetValue(directive, out var existing)) return existing;
        var previous = activeTypeArguments;
        activeTypeArguments = null;
        try
        {
            var syntax = directive.NamespaceOrType;
            UsingAliasTarget target;
            if (syntax is NameSyntax && ResolveNamespaceName(syntax.ToString(), syntax) is { } ns)
                target = new(Namespace: ns);
            else
            {
                // Aliases may name static classes and interfaces without creating values.
                var type = syntax is NameSyntax ? ResolveType(syntax.ToString(), DeclaredNamespace(directive), syntax) : null;
                type ??= BindType(syntax, false, DeclaredNamespace(directive));
                if (type is EnumTypeSymbol enumeration) CheckEnumAccess(enumeration, DeclaredNamespace(directive), syntax);
                if (type is DelegateTypeSymbol { Owner: { } owner, IsAccessibleOutsideOwner: false })
                    diagnostics.Report("SHP1006", $"不能在 using 别名中访问私有委托 {owner}。", directive);
                if (syntax is NullableTypeSyntax && type is VariantTypeSymbol { ValueType: var value } &&
                    (value == TypeSymbol.String || value is ArrayTypeSymbol or ListTypeSymbol or DelegateTypeSymbol or NamedTypeSymbol { IsStruct: false }))
                    diagnostics.Report("SHP1004", "using 别名不能直接指向可空引用类型。", directive);
                target = new(Type: type);
            }
            usingAliasTargets[directive] = target;
            return target;
        }
        finally { activeTypeArguments = previous; }
    }

    private static SyntaxList<UsingDirectiveSyntax> UsingDirectives(SyntaxNode? declaration) => declaration switch
    {
        CompilationUnitSyntax root => root.Usings,
        BaseNamespaceDeclarationSyntax ns => ns.Usings,
        _ => default
    };

    private static bool CanUseImports(SyntaxNode context, SyntaxNode? declaration) =>
        context.AncestorsAndSelf().OfType<UsingDirectiveSyntax>().FirstOrDefault()?.Parent != declaration || declaration is null;

    private UsingDirectiveSyntax? UsingAliasAt(string name, SyntaxNode? declaration, string prefix) =>
        UsingDirectives(declaration).FirstOrDefault(d => d.Alias?.Name.Identifier.ValueText == name) ??
        (prefix.Length == 0 ? globalUsingAliases.GetValueOrDefault(name) : null);

    private static (string First, string Suffix, bool Qualified) AliasNameParts(string name)
    {
        var colon = name.IndexOf("::", StringComparison.Ordinal);
        var dot = name.IndexOf('.');
        var separator = colon >= 0 && (dot < 0 || colon < dot) ? colon : dot;
        return separator < 0 ? (name.TrimStart('@'), "", false) :
            (name[..separator].TrimStart('@'), name[(separator + (separator == colon ? 2 : 1))..], separator == colon);
    }

    private TypeSymbol? AliasType(UsingDirectiveSyntax directive, string rest, bool qualified, SyntaxNode site)
    {
        var target = BindUsingAlias(directive);
        if (qualified && target.Namespace is null)
        {
            diagnostics.Report("SHP1004", ":: 左侧需要命名空间别名；类型别名使用点号。", site);
            return null;
        }
        return target.Type is { } type ? rest.Length == 0 ? type : types.GetValueOrDefault(Join(type.ToString(), rest)) :
            types.GetValueOrDefault(Join(target.Namespace!, rest));
    }

    private string? ResolveNamespaceName(string name, SyntaxNode context)
    {
        if (name.Contains('@') || name.Contains('\\')) name = NamespaceName(SyntaxFactory.ParseName(name));
        if (name.StartsWith("global::", StringComparison.Ordinal))
        {
            var absolute = name[8..];
            var firstPart = absolute.Split('.')[0];
            return !types.ContainsKey(firstPart) && nameOfNamespaces.Contains(absolute) ? absolute : null;
        }
        var (first, rest, qualified) = AliasNameParts(name);
        foreach (var (prefix, declaration) in NamespaceScopes(context))
        {
            var alias = CanUseImports(context, declaration) ? UsingAliasAt(first, declaration, prefix) : null;
            var direct = Join(prefix, name);
            var declared = nameOfNamespaces.Contains(Join(prefix, first)) || types.ContainsKey(Join(prefix, first));
            if (alias is not null)
            {
                if (!qualified && declared)
                {
                    diagnostics.Report("SHP1007", "using 别名与同层类型或命名空间声明冲突。", context);
                    return null;
                }
                var target = BindUsingAlias(alias);
                var candidate = target.Namespace is { } ns ? rest.Length == 0 ? ns : Join(ns, rest) : null;
                return candidate is not null && nameOfNamespaces.Contains(candidate) ? candidate : null;
            }
            if (!qualified && types.ContainsKey(Join(prefix, first))) return null;
            if (!qualified && nameOfNamespaces.Contains(direct)) return direct;
            if (!qualified && declared) return null;
        }
        return null;
    }

    private string ExpandUsingNamespaceAlias(string name, SyntaxNode context)
    {
        if (name.StartsWith("global::", StringComparison.Ordinal)) return name;
        var (first, rest, qualified) = AliasNameParts(name);
        foreach (var (prefix, declaration) in NamespaceScopes(context))
        {
            var declared = types.ContainsKey(Join(prefix, first)) || nameOfNamespaces.Contains(Join(prefix, first));
            if (!qualified && declared) return name;
            if (CanUseImports(context, declaration) && UsingAliasAt(first, declaration, prefix) is { } alias)
                return BindUsingAlias(alias).Namespace is { } ns ? "global::" + Join(ns, rest) : name;
        }
        return name;
    }

    private GenericNameSyntax? BuiltinGenericName(ExpressionSyntax syntax, string ns) => BuiltinTypeName(syntax, ns) as GenericNameSyntax;

    private SimpleNameSyntax? BuiltinTypeName(ExpressionSyntax syntax, string ns)
    {
        if (syntax is SimpleNameSyntax simple) return simple;
        var (prefix, name) = syntax switch
        {
            QualifiedNameSyntax qualified => (qualified.Left.ToString(), qualified.Right),
            MemberAccessExpressionSyntax access => (access.Expression.ToString(), access.Name),
            AliasQualifiedNameSyntax alias => (alias.Alias + "::", alias.Name),
            _ => (null, null)
        };
        return prefix is not null && ResolveNamespaceName(prefix, syntax) == ns ? name : null;
    }
}
