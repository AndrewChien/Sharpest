using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<UsingDirectiveSyntax> globalStaticImports = [];
    private readonly Dictionary<UsingDirectiveSyntax, TypeSymbol?> staticImportTargets = [];
    private bool hasStaticImports;

    private void CollectStaticImports(IEnumerable<CompilationUnitSyntax> roots)
    {
        hasStaticImports = roots.Any(root => root.DescendantNodes().OfType<UsingDirectiveSyntax>()
            .Any(d => d.StaticKeyword.IsKind(SyntaxKind.StaticKeyword)));
        globalStaticImports.AddRange(roots.SelectMany(root => root.Usings).Where(d => d.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) &&
            !d.GlobalKeyword.IsKind(SyntaxKind.None)));
    }

    private void ValidateStaticImports(IEnumerable<CompilationUnitSyntax> roots)
    {
        foreach (var directive in roots.SelectMany(root => root.DescendantNodes().OfType<UsingDirectiveSyntax>())
            .Where(d => d.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))) BindStaticImport(directive);
    }

    private TypeSymbol? BindStaticImport(UsingDirectiveSyntax directive)
    {
        if (staticImportTargets.TryGetValue(directive, out var existing)) return existing;
        var previous = activeTypeArguments;
        activeTypeArguments = null;
        try
        {
            var syntax = directive.NamespaceOrType;
            var target = syntax is NameSyntax ? ResolveType(syntax.ToString(), DeclaredNamespace(directive), syntax) : null;
            if (target is not (NamedTypeSymbol or EnumTypeSymbol) || ContainsTypeParameter(target))
            {
                diagnostics.Report("SHP1004", "using static 需要已支持的源码类型或枚举；不能导入命名空间、开放泛型或尚未实现的内建成员。", directive);
                target = null;
            }
            if (target is EnumTypeSymbol enumeration) CheckEnumAccess(enumeration, DeclaredNamespace(directive), syntax);
            staticImportTargets[directive] = target;
            return target;
        }
        finally { activeTypeArguments = previous; }
    }

    private IEnumerable<TypeSymbol> StaticImports(SyntaxNode? declaration, string prefix)
    {
        if (!hasStaticImports) return [];
        var directives = UsingDirectives(declaration).Where(d => d.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) &&
            d.GlobalKeyword.IsKind(SyntaxKind.None));
        if (prefix.Length == 0) directives = directives.Concat(globalStaticImports);
        return directives.Select(BindStaticImport).OfType<TypeSymbol>().Distinct();
    }

    private IEnumerable<TypeSymbol> StaticImportedTypes(string name, SyntaxNode? declaration, string prefix)
    {
        foreach (var owner in StaticImports(declaration, prefix))
            if (types.GetValueOrDefault(Join(owner.ToString(), name)) is { } nested && nested switch
            {
                EnumTypeSymbol enumeration => enumeration.IsAccessibleOutsideType,
                DelegateTypeSymbol callable => callable.IsAccessibleOutsideOwner,
                _ => false
            }) yield return nested;
    }

    private bool HasEnclosingMember(string name, string container, SyntaxNode site)
    {
        if (site.Ancestors().OfType<ParameterSyntax>().Any(p => p.Parent?.Parent is RecordDeclarationSyntax)) return false;
        while (container.Length != 0)
        {
            var owner = genericTypeOwners.GetValueOrDefault(container) ?? types.GetValueOrDefault(container) as NamedTypeSymbol;
            if (owner is not null && typeDeclarations.FirstOrDefault(d => d.Symbol == (owner.GenericDefinition ?? owner)).Syntax?.Members.Any(member => member switch
            {
                BaseFieldDeclarationSyntax field => field.Declaration.Variables.Any(v => v.Identifier.ValueText == name),
                PropertyDeclarationSyntax property => property.Identifier.ValueText == name,
                MethodDeclarationSyntax method => method.Identifier.ValueText == name,
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText == name,
                DelegateDeclarationSyntax callable => callable.Identifier.ValueText == name,
                _ => false
            }) == true) return true;
            var separator = container.LastIndexOf('.');
            container = separator < 0 ? "" : container[..separator];
        }
        return false;
    }

    // Keep properties as declarations: constant initializers bind before getter symbols exist.
    private sealed record StaticImportValue(MemberConstant? Constant = null, EnumMemberSymbol? Enum = null,
        NamedTypeSymbol? Owner = null, PropertyDeclarationSyntax? Property = null, TypeSymbol? Type = null);
    private sealed record StaticImportLookup(List<FunctionSymbol> Methods, List<StaticImportValue> Values);

    private StaticImportLookup LookupStaticImport(string name, SyntaxNode site, bool invocable = false)
    {
        foreach (var (prefix, declaration) in NamespaceScopes(site))
        {
            if (types.ContainsKey(Join(prefix, name)) || nameOfNamespaces.Contains(Join(prefix, name)) ||
                UsingAliasAt(name, declaration, prefix) is not null) return new([], []);
            if (!CanUseImports(site, declaration)) continue;
            var methods = new List<FunctionSymbol>();
            var values = new List<StaticImportValue>();
            var hasMethods = false;
            foreach (var owner in StaticImports(declaration, prefix))
            {
                if (owner is EnumTypeSymbol enumeration && enumeration.Members.FirstOrDefault(m => m.Name == name) is { } member && !invocable)
                    values.Add(new(Enum: member));
                if (owner is not NamedTypeSymbol named) continue;
                if (!invocable && memberConstants.TryGetValue(named, out var constants) &&
                    constants.GetValueOrDefault(name) is { IsAccessibleOutsideType: true } constant) values.Add(new(Constant: constant));
                var syntax = typeDeclarations.First(d => d.Symbol == (named.GenericDefinition ?? named)).Syntax;
                foreach (var property in syntax.Members.OfType<PropertyDeclarationSyntax>().Where(p => p.Identifier.ValueText == name &&
                    p.Modifiers.Any(SyntaxKind.StaticKeyword) && (named.IsInterface || p.Modifiers.Any(SyntaxKind.PublicKeyword) || p.Modifiers.Any(SyntaxKind.InternalKeyword))))
                    if (!invocable || staticProperties.GetValueOrDefault(Join(named.FullName, name))?.ReturnType is DelegateTypeSymbol)
                        values.Add(new(Owner: named, Property: property));
                if (!syntax.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == name &&
                    m.Modifiers.Any(SyntaxKind.StaticKeyword) && (named.IsInterface || m.Modifiers.Any(SyntaxKind.PublicKeyword) || m.Modifiers.Any(SyntaxKind.InternalKeyword)) &&
                    !m.ParameterList.Parameters.Any(p => p.Modifiers.Any(SyntaxKind.ThisKeyword)))) continue;
                hasMethods = true;
                if (functions.GetValueOrDefault(Join(named.FullName, name)) is { } method)
                    methods.AddRange((MethodOverloads(method) ?? [method]).Where(m => m.Receiver is null && m.IsAccessibleOutsideContainer &&
                        !(extensionMethods.GetValueOrDefault(name)?.Any(e => ReferenceEquals(e.Symbol, m)) ?? false)));
            }
            if (!invocable)
            {
                values.AddRange(StaticImportedTypes(name, declaration, prefix).Select(t => new StaticImportValue(Type: t)));
                values.AddRange(NamespaceImports(declaration, prefix).Select(ns => types.GetValueOrDefault(Join(ns, name)))
                    .OfType<TypeSymbol>().Select(t => new StaticImportValue(Type: t)));
            }
            values = values.Distinct().ToList();
            // Imported method groups take precedence; invocation ignores non-invocable values.
            if (hasMethods) return new(methods.Distinct().ToList(), []);
            if (values.Count != 0) return new([], values);
        }
        return new([], []);
    }

    private StaticImportValue? ImportedStaticValue(string name, string container, SyntaxNode site, bool invocable = false)
    {
        if (!hasStaticImports || HasEnclosingMember(name, container, site)) return null;
        var values = LookupStaticImport(name, site, invocable).Values;
        if (values.Count > 1) diagnostics.Report("SHP1007", $"名称 {name} 的静态导入存在歧义。", site);
        return values.FirstOrDefault();
    }

    private sealed partial class BodyBinder
    {
        private List<FunctionSymbol> ImportedStaticMethods(SimpleNameSyntax name, bool invocation = false) =>
            !frontend.hasStaticImports || frontend.HasEnclosingMember(name.Identifier.ValueText, function.Container, name) ? [] :
                frontend.LookupStaticImport(name.Identifier.ValueText, name, invocation).Methods;

        private FunctionSymbol? ImportedStaticGetter(IdentifierNameSyntax name, bool invocation = false) =>
            frontend.ImportedStaticValue(name.Identifier.ValueText, function.Container, name, invocation) is
                { Owner: { } owner, Property: { } property } ?
                frontend.staticProperties.GetValueOrDefault(Join(owner.FullName, property.Identifier.ValueText)) : null;

        private List<FunctionSymbol>? MethodGroupOverloads(FunctionSymbol target, ExpressionSyntax syntax) =>
            GetMethodGroupInput(syntax)?.Candidates ?? frontend.MethodOverloads(target);
    }
}
