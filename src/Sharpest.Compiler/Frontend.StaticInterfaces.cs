using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private bool ResolveStaticConstraintMember(ExpressionSyntax expression, SyntaxNode site,
            out FunctionSymbol? target, out bool rebound, bool? getter = false, bool setter = false)
        {
            target = null; rebound = false;
            if (expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax name } member ||
                IsValueReceiver(name) || frontend.activeTypeArguments?.GetValueOrDefault(name.Identifier.ValueText) is not { } type)
                return false;
            if (type is TypeParameterSymbol parameter)
                target = setter ? frontend.ResolveConstraintSetter(parameter, member.Name.Identifier.ValueText, site, staticMember: true)
                    : frontend.ResolveConstraintMethod(parameter, member.Name.Identifier.ValueText, site, getter, staticMember: true);
            else if (type is NamedTypeSymbol concrete &&
                (setter ? frontend.constraintSetterBindings : frontend.constraintCallBindings).TryGetValue(site, out var binding))
            {
                target = frontend.ResolveConstraintImplementation(concrete, binding, ConstraintTypeContext(), site);
                rebound = true;
            }
            if (!setter && target?.SourceName.StartsWith("<set_", StringComparison.Ordinal) == true) target = null;
            if (target?.Name.StartsWith("<get_", StringComparison.Ordinal) == true && member.Name is GenericNameSyntax)
            {
                diagnostics.Report("SHP1004", "属性读取不能提供方法类型实参。", site);
                target = null;
            }
            if (target is null && !setter)
                diagnostics.Report("SHP3038", "类型参数需要匹配的 static abstract 接口成员约束；不能回退到同名普通类型。", site);
            return true;
        }

        private void RecordConstraintBinding(FunctionSymbol target, SyntaxNode site)
        {
            if (frontend.IsOpenFunction(function) && frontend.constraintDeclarations.TryGetValue(target, out var contract))
                frontend.constraintCallBindings.TryAdd(site, new(contract, ConstraintTypeContext(),
                    frontend.genericBindings.TryGetValue(target, out var binding) ? binding.Arguments : null));
        }
    }
}
