using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<string> nameOfNamespaces = ["System", "System.Collections", "System.Collections.Generic",
        "System.Runtime", "System.Runtime.CompilerServices", "System.Runtime.InteropServices",
        "Sharpest", "Sharpest.Collections", "Sharpest.CompilerServices"];

    private void CollectNameOfNamespace(string name)
    {
        while (nameOfNamespaces.Add(name))
        {
            var separator = name.LastIndexOf('.');
            if (separator < 0) break;
            name = name[..separator];
        }
    }

    private static bool IsNameOfSyntax(InvocationExpressionSyntax syntax) =>
        syntax.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" };

    private sealed partial class BodyBinder
    {
        // A name can denote a value, a type, a namespace, or a method group.
        // This descriptor deliberately contains no executable HIR.
        private sealed record NameOfEntity(TypeSymbol? Type = null, string? Namespace = null);

        private NamedTypeSymbol? NameOfOwner => frontend.genericTypeOwners.GetValueOrDefault(function.Container) ??
            frontend.types.GetValueOrDefault(function.Container) as NamedTypeSymbol;

        private bool IsNameOfOperator(InvocationExpressionSyntax syntax) => IsNameOfSyntax(syntax) &&
            scope.Lookup("nameof") is null && scope.LookupFunction("nameof") is null &&
            NameOfDeclaration(NameOfOwner, "nameof") is null &&
            ImportedStaticMethods((IdentifierNameSyntax)syntax.Expression, invocation: true).Count == 0 &&
            ImportedStaticGetter((IdentifierNameSyntax)syntax.Expression, invocation: true) is null &&
            frontend.ResolveType("nameof", function.Container, syntax) is null && NameOfNamespace("nameof", syntax) is null;

        private HirStringLiteral BindNameOf(InvocationExpressionSyntax syntax)
        {
            var arguments = syntax.ArgumentList.Arguments;
            var name = "";
            if (arguments.Count != 1 || arguments[0].NameColon is not null || !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None))
                diagnostics.Report("SHP1004", "nameof 需要一个无名称、无引用修饰符的命名实体。", syntax);
            else
            {
                var operand = arguments[0].Expression;
                if (ResolveNameOf(operand) is not null)
                    name = operand switch
                    {
                        SimpleNameSyntax simple => simple.Identifier.ValueText,
                        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
                        _ => ""
                    };
            }
            return new(Encoding.UTF8.GetBytes(name), SourceLocation.At(syntax));
        }

        private NameOfEntity? ResolveNameOf(ExpressionSyntax syntax, bool receiver = false)
        {
            if (syntax is IdentifierNameSyntax identifier)
            {
                var name = identifier.Identifier.ValueText;
                if (scope.Lookup(name) is { } variable)
                {
                    var location = SourceLocation.At(syntax);
                    if (variable.Location.Path == location.Path && (variable.Location.Line > location.Line ||
                        variable.Location.Line == location.Line && variable.Location.Column > location.Column))
                    {
                        diagnostics.Report("SHP1002", "nameof 不能在局部变量或常量声明之前引用该名称。", syntax);
                        return null;
                    }
                    return new(variable.Type);
                }
                scope.NonlocalUses.Add(name);
                if (scope.LookupFunction(name) is not null && !receiver) return new();
                if (frontend.activeTypeArguments?.GetValueOrDefault(name) is { } parameter) return new(parameter);
                if (NameOfDeclaration(NameOfOwner, name) is not null)
                    return ResolveNameOfMember(NameOfOwner!, identifier, receiver);
            }
            if (frontend.hasStaticImports && syntax is IdentifierNameSyntax importedName &&
                !frontend.HasEnclosingMember(importedName.Identifier.ValueText, function.Container, syntax))
            {
                if (frontend.ImportedStaticValue(importedName.Identifier.ValueText, function.Container, syntax) is { Type: null } value)
                {
                    if (!receiver) return new();
                    if (value.Enum is { } member) return new(member.DeclaringType);
                    if (value.Constant is { } constant) return new(frontend.BindType(constant.Field.Declaration.Type, false, constant.Owner.FullName));
                    if (value.Property is { } property) return new(frontend.BindType(property.Type, false, value.Owner!.FullName));
                }
                if (!receiver && ImportedStaticMethods(importedName).Count != 0) return new();
            }
            if (syntax is ThisExpressionSyntax && receiver && Receiver is { } self) return new(self.Type);
            if (syntax is PredefinedTypeSyntax primitive && receiver)
                return new(frontend.BindType(primitive, false, function.Container));
            if (syntax is SimpleNameSyntax or MemberAccessExpressionSyntax || receiver && syntax is AliasQualifiedNameSyntax)
            {
                if (syntax is not MemberAccessExpressionSyntax member || !HasNameOfValueRoot(member.Expression))
                {
                    if (NameOfType(syntax) is { } type) return new(type);
                    if (NameOfNamespace(syntax.ToString(), syntax) is { } ns) return new(Namespace: ns);
                }
                if (syntax is MemberAccessExpressionSyntax access && access.IsKind(SyntaxKind.SimpleMemberAccessExpression) &&
                    ResolveNameOf(access.Expression, receiver: true) is { } target)
                {
                    if (target.Type is { } memberType) return ResolveNameOfMember(memberType, access.Name, receiver);
                    if (target.Namespace is { } prefix)
                    {
                        var qualified = SyntaxFactory.ParseName(Join(prefix, access.Name.ToString()));
                        if (NameOfType(qualified) is { } imported) return new(imported);
                    }
                }
            }
            diagnostics.Report("SHP1002", "nameof 需要当前作用域内可访问的名称；不能使用调用、构造、索引、运算或未解析名称。", syntax);
            return null;
        }

        private bool HasNameOfValueRoot(ExpressionSyntax syntax)
        {
            while (syntax is MemberAccessExpressionSyntax member) syntax = member.Expression;
            return syntax is ThisExpressionSyntax || syntax is IdentifierNameSyntax name &&
                (scope.Lookup(name.Identifier.ValueText) is not null || NameOfDeclaration(NameOfOwner, name.Identifier.ValueText) is not null ||
                    frontend.ImportedStaticValue(name.Identifier.ValueText, function.Container, name) is { Type: null });
        }

        private TypeSymbol? NameOfType(ExpressionSyntax syntax)
        {
            var type = frontend.ResolveType(syntax.ToString(), function.Container, syntax);
            var generic = syntax as GenericNameSyntax ?? (syntax as MemberAccessExpressionSyntax)?.Name as GenericNameSyntax ??
                (syntax as QualifiedNameSyntax)?.Right as GenericNameSyntax;
            if (type is null && generic is not null && !generic.IsUnboundGenericName &&
                generic.Identifier.ValueText is "List" or "Span" or "ReadOnlySpan" or "Func" or "Action" &&
                frontend.BuiltinGenericName(syntax, generic.Identifier.ValueText == "List" ? "System.Collections.Generic" : "System") is not null)
                // Keep the original argument nodes and their lexical namespace/import context.
                type = frontend.BindType(generic, false, function.Container);
            if (type is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, syntax);
            if (type is DelegateTypeSymbol { Owner: { } owner, IsAccessibleOutsideOwner: false } && function.Container != owner)
                diagnostics.Report("SHP1006", "不能访问私有委托类型。", syntax);
            return type;
        }

        private string? NameOfNamespace(string name, SyntaxNode context) => frontend.ResolveNamespaceName(name, context);

        private MemberDeclarationSyntax? NameOfDeclaration(NamedTypeSymbol? owner, string name)
        {
            if (owner is null) return null;
            var members = frontend.typeDeclarations.FirstOrDefault(declaration => declaration.Symbol == (owner.GenericDefinition ?? owner)).Syntax?
                .Members.Where(member => member switch
                {
                    BaseFieldDeclarationSyntax field => field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == name),
                    PropertyDeclarationSyntax property => property.Identifier.ValueText == name,
                    MethodDeclarationSyntax method => method.Identifier.ValueText == name,
                    _ => false
                }).ToArray() ?? [];
            // A method group remains accessible if any of its overloads is accessible.
            return members.FirstOrDefault(member => member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Modifiers.Any(SyntaxKind.InternalKeyword)) ??
                members.FirstOrDefault();
        }

        private NameOfEntity? ResolveNameOfMember(TypeSymbol type, SimpleNameSyntax syntax, bool receiver)
        {
            var name = syntax.Identifier.ValueText;
            if (type is EnumTypeSymbol enumeration && syntax is IdentifierNameSyntax && enumeration.Members.Any(member => member.Name == name))
                return new(enumeration);
            if (type is NamedTypeSymbol owner)
            {
                var declaration = NameOfDeclaration(owner, name);
                if (declaration is not null)
                {
                    var accessible = declaration.Modifiers.Any(SyntaxKind.PublicKeyword) || declaration.Modifiers.Any(SyntaxKind.InternalKeyword) ||
                        owner.IsInterface || frontend.SameTypeDefinition(owner.FullName, function.Container);
                    if (!accessible) diagnostics.Report("SHP1006", $"无法访问私有成员 {owner}.{name}。", syntax);
                    if (syntax is IdentifierNameSyntax && !(receiver && declaration is MethodDeclarationSyntax))
                    {
                        if (!receiver) return new();
                        var memberType = declaration switch
                        {
                            BaseFieldDeclarationSyntax field => field.Declaration.Type,
                            PropertyDeclarationSyntax property => property.Type,
                            _ => null
                        };
                        if (memberType is not null)
                        {
                            TypeSymbol? result = null;
                            frontend.InTypeContext(owner, () => result = frontend.BindType(memberType, false, owner.FullName));
                            return new(result);
                        }
                    }
                }
                else if (syntax is IdentifierNameSyntax && owner.Fields.FirstOrDefault(field => field.Name == name) is { } field)
                {
                    CheckFieldAccessibility(field, syntax);
                    return new(field.Type);
                }
            }
            diagnostics.Report("SHP1002", $"nameof 无法解析成员 {type}.{name}；带类型实参的方法组和外部元数据成员尚未开放。", syntax);
            return null;
        }
    }
}
