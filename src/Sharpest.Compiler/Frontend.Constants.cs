using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private readonly Dictionary<VariableSymbol, HirConstant> localConstants = [];

        private HirConstant? ResolveConstant(ExpressionSyntax syntax)
        {
            if (syntax is IdentifierNameSyntax identifier)
            {
                if (scope.Lookup(identifier.Identifier.ValueText) is { } variable)
                    return localConstants.TryGetValue(variable, out var constant)
                        ? new(constant.Value, constant.Type, SourceLocation.At(syntax)) : null;
                return frontend.ResolveMemberConstant(syntax, function.Container);
            }
            if (syntax is MemberAccessExpressionSyntax access)
            {
                if (IsValueReceiver(access.Expression) && !access.Expression.ToString().StartsWith("global::", StringComparison.Ordinal) &&
                    !(access.Expression is IdentifierNameSyntax name && ConstantReceiverType(name) is { } type &&
                        frontend.ResolveType(name.ToString(), function.Container, name) == type)) return null;
                return frontend.ResolveEnumConstant(syntax, function.Container, null) ?? frontend.ResolveMemberConstant(syntax, function.Container);
            }
            return null;
        }

        private TypeSymbol? ConstantReceiverType(IdentifierNameSyntax name) => scope.Lookup(name.Identifier.ValueText)?.Type ??
            frontend.ResolveMemberConstant(name, function.Container)?.Type;

        public HirConstant? BindScalarConstant(TypeSymbol type, VariableDeclaratorSyntax item)
        {
            if (!IsScalar(type)) frontend.Unsupported(item, "const 目前仅支持 int、byte、char、bool 和枚举");
            var initializer = item.Initializer?.Value;
            var value = initializer is null ? null : initializer.IsKind(SyntaxKind.DefaultLiteralExpression) && IsScalar(type)
                ? new HirConstant(0, type, SourceLocation.At(initializer)) : Constant(initializer, !IsUnchecked(initializer));
            if (value is not null && PatternConstantFits(value, type)) return new(value.Value, type, SourceLocation.At(item));
            diagnostics.Report("SHP1004", "const 需要可隐式转换到声明类型的编译期常量；常量运算默认检查溢出。", item);
            return null;
        }

        private HirStatement BindConstantDeclaration(VariableDeclarationSyntax declaration)
        {
            var type = frontend.BindType(declaration.Type, allowVoid: false, function.Container);
            foreach (var item in declaration.Variables)
            {
                var name = item.Identifier.ValueText;
                if (scope.Lookup(name) is not null || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"局部常量 {name} 与当前或嵌套声明空间冲突。", item);
                if (scope.NonlocalUses.Contains(name))
                    diagnostics.Report("SHP1002", $"局部常量 {name} 不能在声明之前使用。", item);
                var variable = new VariableSymbol(frontend.nextVariable++, name, type, SourceLocation.At(item));
                // Reserve the name before evaluating its initializer: a constant cannot
                // resolve its own name as an outer field or earlier declaration.
                scope.Locals.TryAdd(name, variable);
                if (BindScalarConstant(type, item) is { } value) localConstants.Add(variable, value);
            }
            return new HirEmpty(SourceLocation.At(declaration));
        }
    }
}
