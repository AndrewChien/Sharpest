using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed class MemberConstant(NamedTypeSymbol owner, FieldDeclarationSyntax field, VariableDeclaratorSyntax syntax)
    {
        public NamedTypeSymbol Owner { get; } = owner;
        public FieldDeclarationSyntax Field { get; } = field;
        public VariableDeclaratorSyntax Syntax { get; } = syntax;
        public HirExpression? Value { get; set; }
        public int State { get; set; }
        public bool IsAccessibleOutsideType => Field.Modifiers.Any(SyntaxKind.PublicKeyword) || Field.Modifiers.Any(SyntaxKind.InternalKeyword);
    }

    private readonly Dictionary<NamedTypeSymbol, Dictionary<string, MemberConstant>> memberConstants = [];
    private int memberConstantDepth;

    private static bool IsConstantField(MemberDeclarationSyntax member) =>
        member is FieldDeclarationSyntax field && field.Modifiers.Any(SyntaxKind.ConstKeyword);

    private void CollectMemberConstants(NamedTypeSymbol owner, TypeDeclarationSyntax syntax)
    {
        if (memberConstants.ContainsKey(owner)) return;
        var constants = new Dictionary<string, MemberConstant>(StringComparer.Ordinal);
        memberConstants.Add(owner, constants);
        // Interfaces keep their existing instance-member-only contract.
        if (owner.IsInterface) return;
        var names = TypeMembers(syntax).Select(member => member switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            EnumDeclarationSyntax enumeration => enumeration.Identifier.ValueText,
            _ => null
        }).Where(name => name is not null).ToHashSet(StringComparer.Ordinal);
        if (owner.IsReadOnlyRecord) names.UnionWith(RecordReservedNames);
        foreach (var field in TypeMembers(syntax).OfType<FieldDeclarationSyntax>().Where(IsConstantField))
        {
            CheckModifiers(field.Modifiers, field, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ConstKeyword);
            if (field.AttributeLists.Count != 0) Unsupported(field, "const 成员属性");
            if (field.Modifiers.Count(modifier => !modifier.IsKind(SyntaxKind.ConstKeyword)) > 1)
                diagnostics.Report("SHP1003", "const 成员只能声明一个访问修饰符。", field);
            foreach (var item in field.Declaration.Variables)
            {
                var name = item.Identifier.ValueText;
                if (name == owner.Name || !names.Add(name)) diagnostics.Report("SHP1003", $"重复的成员 {name}。", item);
                if (!constants.TryAdd(name, new(owner, field, item))) diagnostics.Report("SHP1003", $"重复的常量 {name}。", item);
            }
        }
    }

    private void BindMemberConstants()
    {
        for (var index = 0; index < typeDeclarations.Count && !diagnostics.HasErrors; index++)
            foreach (var constant in memberConstants[typeDeclarations[index].Symbol].Values)
            {
                EvaluateMemberConstant(constant);
                if (diagnostics.HasErrors) break;
            }
    }

    private HirExpression? EvaluateMemberConstant(MemberConstant constant)
    {
        if (constant.State == 2) return constant.Value;
        if (constant.State == 1 || memberConstantDepth >= 256)
        {
            diagnostics.Report("SHP3053", constant.State == 1 ? "成员常量存在循环依赖。" : "成员常量依赖超过当前256层限制。", constant.Syntax);
            return null;
        }
        constant.State = 1;
        memberConstantDepth++;
        var previous = activeTypeArguments;
        activeTypeArguments = null;
        try
        {
            InTypeContext(constant.Owner, () =>
            {
                var type = BindType(constant.Field.Declaration.Type, false, constant.Owner.FullName);
                var context = new FunctionSymbol(-1, "<constant>", constant.Owner.FullName, TypeSymbol.Void, [], SourceLocation.At(constant.Syntax));
                constant.Value = new BodyBinder(this, diagnostics, context).BindConstantValue(type, constant.Syntax);
            });
            constant.State = 2;
            return constant.Value;
        }
        finally { activeTypeArguments = previous; memberConstantDepth--; }
    }

    private MemberConstant? FindMemberConstant(string name, string container, SyntaxNode site)
    {
        // A positional record's parameter defaults can qualify its private constants,
        // but the record body is not their unqualified member lookup scope.
        if (site.Ancestors().OfType<ParameterSyntax>().Any(parameter => parameter.Parent?.Parent is RecordDeclarationSyntax)) return null;
        var prefix = container;
        while (true)
        {
            var owner = genericTypeOwners.GetValueOrDefault(prefix) ?? types.GetValueOrDefault(prefix) as NamedTypeSymbol;
            if (owner is not null && memberConstants.TryGetValue(owner, out var constants) && constants.TryGetValue(name, out var constant))
                return constant;
            var separator = prefix.LastIndexOf('.');
            if (separator < 0) return null;
            prefix = prefix[..separator];
        }
    }

    private HirExpression? ResolveMemberConstant(ExpressionSyntax syntax, string container)
    {
        var constant = syntax switch
        {
            IdentifierNameSyntax name => FindMemberConstant(name.Identifier.ValueText, container, name) ??
                ImportedStaticValue(name.Identifier.ValueText, container, name)?.Constant,
            MemberAccessExpressionSyntax access when ResolveType(access.Expression.ToString(), container, access) is NamedTypeSymbol owner &&
                memberConstants.TryGetValue(owner, out var constants) => constants.GetValueOrDefault(access.Name.Identifier.ValueText),
            QualifiedNameSyntax name when ResolveType(name.Left.ToString(), container, name) is NamedTypeSymbol owner &&
                memberConstants.TryGetValue(owner, out var constants) => constants.GetValueOrDefault(name.Right.Identifier.ValueText),
            _ => null
        };
        if (constant is null) return null;
        if (!constant.IsAccessibleOutsideType && !SameTypeDefinition(constant.Owner.FullName, container) &&
            !container.StartsWith(constant.Owner.FullName + ".", StringComparison.Ordinal))
            diagnostics.Report("SHP1006", $"无法从 {container} 访问私有常量 {constant.Owner}.{constant.Syntax.Identifier.ValueText}。", syntax);
        var value = EvaluateMemberConstant(constant);
        return value is null ? null : value with { Location = SourceLocation.At(syntax) };
    }
}
