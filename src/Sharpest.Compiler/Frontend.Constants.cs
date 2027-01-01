using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private readonly Dictionary<VariableSymbol, HirExpression> localConstants = [];

        private HirConstant? ResolveConstant(ExpressionSyntax syntax) => ResolveConstantValue(syntax) as HirConstant;

        private HirExpression? ResolveConstantValue(ExpressionSyntax syntax)
        {
            if (syntax is SizeOfExpressionSyntax size) return frontend.SizeOfConstant(size, function.Container);
            if (syntax is IdentifierNameSyntax identifier)
            {
                if (scope.LookupFunction(identifier.Identifier.ValueText) is not null) return null;
                if (scope.Lookup(identifier.Identifier.ValueText) is { } variable)
                    return localConstants.TryGetValue(variable, out var constant)
                        ? constant with { Location = SourceLocation.At(syntax) } : null;
                return frontend.ResolveMemberConstant(syntax, function.Container) ?? frontend.ResolveEnumConstant(syntax, function.Container, null);
            }
            var receiver = syntax switch
            {
                MemberAccessExpressionSyntax access => access.Expression,
                QualifiedNameSyntax name => name.Left,
                _ => null
            };
            if (receiver is not null)
            {
                if (IsValueReceiver(receiver) && !receiver.ToString().StartsWith("global::", StringComparison.Ordinal) &&
                    !(receiver is IdentifierNameSyntax name && ConstantReceiverType(name) is { } type &&
                        frontend.ResolveType(name.ToString(), function.Container, name) == type)) return null;
                return (HirExpression?)frontend.ResolveEnumConstant(syntax, function.Container, null) ?? frontend.ResolveMemberConstant(syntax, function.Container);
            }
            if (syntax is BinaryExpressionSyntax binary && binary.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression &&
                StringConstant(binary.Left) is { } left && StringConstant(binary.Right) is { } right)
                return new HirConstant(left.Utf8.AsSpan().SequenceEqual(right.Utf8) == binary.IsKind(SyntaxKind.EqualsExpression) ? 1 : 0,
                    TypeSymbol.Bool, SourceLocation.At(syntax));
            return null;
        }

        private TypeSymbol? ConstantReceiverType(IdentifierNameSyntax name) => scope.Lookup(name.Identifier.ValueText)?.Type ??
            frontend.ResolveMemberConstant(name, function.Container)?.Type;

        public HirExpression? BindConstantValue(TypeSymbol type, VariableDeclaratorSyntax item)
        {
            if (type == TypeSymbol.String)
            {
                if (item.Initializer is { } stringInitializer && StringConstant(stringInitializer.Value) is { } text) return text;
                diagnostics.Report("SHP1004", "const string 需要非空引用的有效 UTF-8 编译期字符串；不能调用函数、使用普通变量或格式化标量。", item);
                return null;
            }
            if (!IsScalar(type) && !IsNumeric(type)) frontend.Unsupported(item, "const 目前仅支持已支持的数值、bool、枚举和 string");
            var initializer = item.Initializer?.Value;
            var value = initializer is null ? null : initializer.IsKind(SyntaxKind.DefaultLiteralExpression) && (IsScalar(type) || IsNumeric(type))
                ? new HirConstant(0, type, SourceLocation.At(initializer)) : Constant(initializer, !IsUnchecked(initializer));
            if (value is not null && (PatternConstantFits(value, type) || NumericTypes.ConstantConversion(value, type))) return new HirConstant(NumericTypes.Convert(value.Value, value.Type, type), type, SourceLocation.At(item));
            diagnostics.Report("SHP1004", "const 需要可隐式转换到声明类型的编译期常量；常量运算默认检查溢出。", item);
            return null;
        }

        private HirStatement BindConstantDeclaration(VariableDeclarationSyntax declaration)
        {
            var type = frontend.BindType(declaration.Type, allowVoid: false, function.Container);
            foreach (var item in declaration.Variables)
            {
                var name = item.Identifier.ValueText;
                if (scope.Declares(name) || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"局部常量 {name} 与当前或嵌套声明空间冲突。", item);
                if (scope.NonlocalUses.Contains(name))
                    diagnostics.Report("SHP1002", $"局部常量 {name} 不能在声明之前使用。", item);
                var variable = new VariableSymbol(frontend.nextVariable++, name, type, SourceLocation.At(item));
                // Reserve the name before evaluating its initializer: a constant cannot
                // resolve its own name as an outer field or earlier declaration.
                scope.Locals.TryAdd(name, variable);
                if (BindConstantValue(type, item) is { } value) localConstants.Add(variable, value);
            }
            return new HirEmpty(SourceLocation.At(declaration));
        }
    }
}
