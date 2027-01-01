using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<TypeDeclarationSyntax, IReadOnlyList<TypeDeclarationSyntax>> partialTypeParts = [];

    private void CollectTypeParts(IEnumerable<CompilationUnitSyntax> roots)
    {
        var groups = new Dictionary<string, List<TypeDeclarationSyntax>>(StringComparer.Ordinal);
        foreach (var root in roots) Visit(root.Members, "");
        foreach (var parts in groups.Values.Where(parts => parts.Count > 1 && parts.Any(part => part.Modifiers.Any(SyntaxKind.PartialKeyword))))
        {
            var first = parts[0];
            foreach (var part in parts)
            {
                partialTypeParts.Add(part, parts);
                if (!part.Modifiers.Any(SyntaxKind.PartialKeyword))
                    diagnostics.Report("SHP3068", "同名类型的所有部分都必须声明 partial。", part);
                if (part.Kind() != first.Kind() || !Names(part).SequenceEqual(Names(first)))
                    diagnostics.Report("SHP3068", "partial 类型各部分需要相同的类型种类、类型参数名称与顺序。", part);
            }
            var access = parts.SelectMany(part => part.Modifiers)
                .Where(token => token.IsKind(SyntaxKind.PublicKeyword) || token.IsKind(SyntaxKind.InternalKeyword))
                .Select(token => token.Kind()).Distinct().Count();
            if (access > 1) diagnostics.Report("SHP3068", "partial 类型各部分的显式访问修饰符必须一致。", first);
            if (parts.Any(part => part.Modifiers.Any(SyntaxKind.StaticKeyword)) && parts.Any(part => part.Modifiers.Any(SyntaxKind.SealedKeyword)))
                diagnostics.Report("SHP3068", "partial 静态类不能同时显式声明 sealed。", first);
            if (parts.OfType<RecordDeclarationSyntax>().Count(part => part.ParameterList is not null) > 1)
                diagnostics.Report("SHP3068", "partial 记录只能有一个部分声明位置参数列表。", first);
        }

        static IEnumerable<string> Names(TypeDeclarationSyntax type) =>
            type.TypeParameterList?.Parameters.Select(parameter => parameter.Identifier.ValueText) ?? [];

        void Visit(SyntaxList<MemberDeclarationSyntax> members, string prefix)
        {
            foreach (var member in members)
                if (member is BaseNamespaceDeclarationSyntax ns) Visit(ns.Members, Join(prefix, NamespaceName(ns.Name)));
                else if (member is ClassDeclarationSyntax or StructDeclarationSyntax or InterfaceDeclarationSyntax or RecordDeclarationSyntax)
                {
                    var type = (TypeDeclarationSyntax)member;
                    var key = Join(prefix, type.Identifier.ValueText) + "`" + (type.TypeParameterList?.Parameters.Count ?? 0);
                    if (!groups.TryGetValue(key, out var parts)) groups.Add(key, parts = []);
                    parts.Add(type);
                }
        }
    }

    private IReadOnlyList<TypeDeclarationSyntax> TypeParts(TypeDeclarationSyntax syntax) =>
        partialTypeParts.TryGetValue(syntax, out var parts) ? parts : [syntax];

    // Enumerate original nodes: rebuilding a merged syntax tree would lose each
    // part's imports, aliases, diagnostic locations and lexical unsafe context.
    private IEnumerable<MemberDeclarationSyntax> TypeMembers(TypeDeclarationSyntax syntax) =>
        TypeParts(syntax).SelectMany(part => part.Members);

    private IEnumerable<MemberDeclarationSyntax> TypeMembers(NamedTypeSymbol owner) =>
        typeDeclarations.FirstOrDefault(declaration => declaration.Symbol == (owner.GenericDefinition ?? owner)).Syntax is { } syntax
            ? TypeMembers(syntax) : [];

    private bool TypeHasModifier(TypeDeclarationSyntax syntax, SyntaxKind modifier) =>
        TypeParts(syntax).Any(part => part.Modifiers.Any(modifier));

    private IEnumerable<TypeParameterConstraintClauseSyntax> TypeConstraints(TypeDeclarationSyntax syntax) =>
        TypeParts(syntax).Count == 1 ? syntax.ConstraintClauses : TypeParts(syntax)
            .SelectMany(part => part.ConstraintClauses).GroupBy(clause => clause.Name.Identifier.ValueText).Select(group => group.First());

    private void CheckPartialConstraints(NamedTypeSymbol owner, TypeDeclarationSyntax syntax)
    {
        if (TypeParts(syntax).Count == 1 || owner.TypeArguments.Count == 0) return;
        var parameters = owner.TypeArguments.Cast<TypeParameterSymbol>().ToArray();
        var previous = bindingConstraintShape;
        bindingConstraintShape = true;
        try
        {
            foreach (var part in TypeParts(syntax))
            {
                var declared = CollectTypeParameters(part.TypeParameterList!, part.ConstraintClauses);
                if (part.ConstraintClauses.Count == 0) continue;
                foreach (var actual in declared)
                {
                    var expected = parameters.First(parameter => parameter.Name == actual.Name);
                    var clause = part.ConstraintClauses.FirstOrDefault(clause => clause.Name.Identifier.ValueText == actual.Name);
                    var interfaces = (clause?.Constraints.OfType<TypeConstraintSyntax>() ?? [])
                        .Where(constraint => constraint.Type is not IdentifierNameSyntax { Identifier.Text: "unmanaged" })
                        .Select(constraint => BindInterfaceType(constraint.Type, owner.FullName, "SHP3038"))
                        .Where(contract => contract is not null).ToArray();
                    var distinct = interfaces.ToHashSet();
                    if (interfaces.Length != distinct.Count)
                        diagnostics.Report("SHP3038", "重复的接口约束。", (SyntaxNode?)clause ?? part);
                    if (expected.Constraint != actual.Constraint || expected.HasConstructorConstraint != actual.HasConstructorConstraint ||
                        !distinct.SetEquals(expected.Interfaces))
                        diagnostics.Report("SHP3068", "多个 partial 部分声明泛型约束时，整组约束必须等价。", (SyntaxNode?)clause ?? part);
                }
            }
        }
        finally { bindingConstraintShape = previous; }
    }
}
