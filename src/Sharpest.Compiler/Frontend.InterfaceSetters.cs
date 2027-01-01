using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<SyntaxNode, ConstraintCallBinding> constraintSetterBindings = [];

    private FieldSymbol? FindInterfaceAutoProperty(NamedTypeSymbol type, FunctionSymbol required)
    {
        bool setter = required.SourceName.StartsWith("<set_", StringComparison.Ordinal);
        if (required.Receiver is null || required.ReturnMode != ParameterMode.Value ||
            required.Parameters.Count != (setter ? 2 : 1) ||
            !setter && !required.SourceName.StartsWith("<get_", StringComparison.Ordinal)) return null;
        var field = type.Fields.FirstOrDefault(field => field.Name == required.SourceName[5..^1] && field.IsAutoProperty);
        if (field is null || (setter ? (initSetters.Contains(required) ? !field.HasInitSetter : !field.HasSetter) || field.Type != required.Parameters[^1].Type
                : !field.Type.IsCopy || field.Type != required.ReturnType)) return null;
        bool accessible = !setter && type.IsReadOnlyRecord || typeDeclarations.Any(declaration => ReferenceEquals(declaration.Symbol, type) &&
            TypeMembers(declaration.Syntax).OfType<PropertyDeclarationSyntax>().Any(property =>
                property.Identifier.ValueText == field.Name && property.Modifiers.Any(SyntaxKind.PublicKeyword) &&
                (!setter || property.AccessorList!.Accessors.Any(accessor =>
                    accessor.IsKind(initSetters.Contains(required) ? SyntaxKind.InitAccessorDeclaration : SyntaxKind.SetAccessorDeclaration) && accessor.Modifiers.Count == 0))));
        return accessible ? field : null;
    }

    private FunctionSymbol? ResolveConstraintSetter(TypeParameterSymbol parameter, string name, SyntaxNode site, bool staticMember = false)
    {
        var member = ResolveConstraintMethod(parameter, name, site, getter: null, staticMember: staticMember);
        return member is null ? null : (MethodOverloads(member) ?? [member]).FirstOrDefault(candidate =>
            candidate.SourceName == "<set_"+name+">" && candidate.Parameters.Count == (staticMember ? 1 : 2));
    }

    private List<IndexerSymbol> ConstraintIndexers(TypeParameterSymbol parameter, SyntaxNode site)
    {
        var member = ResolveConstraintMethod(parameter, "Item", site, getter: null);
        if (member is null || types.GetValueOrDefault(constraintDeclarations[member].Container) is not NamedTypeSymbol owner ||
            !indexers.TryGetValue(owner, out var declarations))
        {
            diagnostics.Report("SHP3012", "类型参数需要声明了实例索引器的接口约束。", site);
            return [];
        }
        return declarations.Select(declaration =>
        {
            var getter = declaration.Getter is { } get ? ConstraintMethod(parameter, get) : null;
            var setter = declaration.Setter is { } set ? ConstraintMethod(parameter, set) : null;
            var accessor = (getter ?? setter)!;
            var signature = declaration.Signature with
            {
                Receiver = accessor.Receiver,
                Parameters = accessor.Parameters.Take(declaration.Signature.Parameters.Count).ToArray()
            };
            return new IndexerSymbol(signature, getter, setter);
        }).ToList();
    }

    private sealed partial class BodyBinder
    {
        private void RecordConstraintSetter(FunctionSymbol setter, SyntaxNode site)
        {
            if (frontend.IsOpenFunction(function) && frontend.constraintDeclarations.TryGetValue(setter, out var contract))
                frontend.constraintSetterBindings.TryAdd(site, new(contract, ConstraintTypeContext()));
        }

        private HirExpression? RebindConstraintSetter(HirExpression receiver, SyntaxNode site, BracketedArgumentListSyntax? arguments = null,
            bool initializing = false)
        {
            if (!frontend.IsConcreteGenericFunction(function) || receiver.Type is not NamedTypeSymbol owner ||
                !frontend.constraintSetterBindings.TryGetValue(site, out var binding)) return null;
            var (required, _) = frontend.ConstraintSignature(binding, ConstraintTypeContext(), site);
            if (arguments is null && frontend.FindInterfaceAutoProperty(owner, required) is { } field)
                return initializing ? new HirField(receiver, field, SourceLocation.At(site)) : ReadField(receiver, field, SourceLocation.At(site));
            var setter = frontend.FindInterfaceImplementation(owner, required);
            if (setter is null)
            {
                diagnostics.Report("SHP3041", $"{owner} 缺少接口 setter {binding.Contract.SourceName} 的匹配实现。", site);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(site));
            }
            if (arguments is null) return PropertyTarget(setter, receiver, null, site, initializing);
            var signature = setter with { Parameters = setter.Parameters.SkipLast(1).ToArray() };
            return BindIndexerArguments(signature, arguments) is { } inputs
                ? PropertyTarget(setter, receiver, inputs.Values, site, initializing, indexEvaluationOrder: inputs.Order)
                : new HirConstant(0, TypeSymbol.Int, SourceLocation.At(site));
        }
    }
}
