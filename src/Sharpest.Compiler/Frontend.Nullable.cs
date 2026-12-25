using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private TypeSymbol BindNullableType(NullableTypeSyntax syntax, string container)
    {
        var value = BindType(syntax.ElementType, false, container);
        if (value.IsBorrowedValue || value is VariantTypeSymbol { IsNullable: true })
            diagnostics.Report("SHP3029", "可空值不能存储借用视图或直接嵌套可空类型。", syntax);
        return VariantOf(value, null, nullable: true);
    }

    private sealed partial class BodyBinder
    {
        private static bool IsNull(ExpressionSyntax syntax) => syntax is ParenthesizedExpressionSyntax parentheses
            ? IsNull(parentheses.Expression) : syntax.IsKind(SyntaxKind.NullLiteralExpression);

        private HirExpression BindNull(TypeSymbol? expected, SyntaxNode syntax)
        {
            if (expected is VariantTypeSymbol { IsNullable: true } nullable)
                return new HirVariant(nullable, 0, null, SourceLocation.At(syntax));
            diagnostics.Report("SHP3029", "null 需要显式的 T? 上下文；普通拥有值保持非空。", syntax);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }

        private HirExpression LiftNullable(HirExpression value, VariantTypeSymbol target, SyntaxNode syntax)
        {
            var payload = value;
            if (target.ValueType == TypeSymbol.Int) payload = PromoteByte(payload);
            if (target.ValueType == TypeSymbol.Byte && value.Type == TypeSymbol.Int &&
                syntax is ExpressionSyntax expression && Constant(expression) is { Value: >= 0 and <= 255 })
                payload = new HirUnary(UnaryOperator.NarrowByte, payload, TypeSymbol.Byte, payload.Location);
            if (target.ValueType is EnumTypeSymbol && syntax is ExpressionSyntax number && EnumOperations.IsZero(Constant(number)))
                payload = ConvertScalar(payload, target.ValueType, payload.Location);
            RequireType(payload, target.ValueType, syntax);
            return new HirVariant(target, 1, payload, value.Location);
        }

        private HirExpression BindNullableConstruction(VariantTypeSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            var supplied = arguments?.Arguments ?? default;
            if (initializer is not null || supplied.Count > 1 || supplied.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                diagnostics.Report("SHP3029", "可空构造仅支持零个或一个按值实参，不支持初始化器。", syntax);
            if (supplied.Count == 0) return new HirVariant(type, 0, null, SourceLocation.At(syntax));
            var payload = BindExpression(supplied[0].Expression, type.ValueType);
            RequireType(payload, type.ValueType, supplied[0]);
            return new HirVariant(type, 1, payload, SourceLocation.At(syntax));
        }

        private HirExpression BindNullableMember(HirExpression value, VariantTypeSymbol type, MemberAccessExpressionSyntax syntax)
        {
            if (syntax.Name is IdentifierNameSyntax { Identifier.ValueText: "HasValue" })
                return new HirVariantTest(value, 1, value.Location);
            if (syntax.Name is IdentifierNameSyntax { Identifier.ValueText: "Value" })
            {
                if (!type.ValueType.IsCopy)
                    diagnostics.Report("SHP3029", "拥有型可空值的 Value 不能隐式复制或消费；请显式转换为负载类型或使用消费式匹配。", syntax);
                return new HirVariantUnwrap(value, 1, value.Location);
            }
            diagnostics.Report("SHP3029", "当前可空属性为 HasValue 和 Copy 负载的 Value。", syntax);
            return value;
        }

        private HirExpression BindNullComparison(BinaryExpressionSyntax syntax)
        {
            if (syntax.Kind() is not (SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression))
            {
                diagnostics.Report("SHP3029", "null 只支持 == / != 比较。", syntax);
                return new HirConstant(0, TypeSymbol.Bool, SourceLocation.At(syntax));
            }
            var value = BindExpression(IsNull(syntax.Left) ? syntax.Right : syntax.Left);
            if (value.Type is not VariantTypeSymbol { IsNullable: true })
                diagnostics.Report("SHP3029", "null 比较需要 T?，不适用于普通拥有值或 Option。", syntax);
            return new HirVariantTest(value, syntax.IsKind(SyntaxKind.EqualsExpression) ? 0 : 1, SourceLocation.At(syntax));
        }

        private HirExpression BindNullPattern(IsPatternExpressionSyntax syntax)
        {
            var value = BindExpression(syntax.Expression);
            var pattern = syntax.Pattern;
            bool negated = false;
            while (pattern is ParenthesizedPatternSyntax or UnaryPatternSyntax { RawKind: (int)SyntaxKind.NotPattern })
            {
                if (pattern is ParenthesizedPatternSyntax parentheses) pattern = parentheses.Pattern;
                else { negated = !negated; pattern = ((UnaryPatternSyntax)pattern).Pattern; }
            }
            var matchesNull = pattern is ConstantPatternSyntax constant && IsNull(constant.Expression);
            var matchesValue = pattern is RecursivePatternSyntax { Type: null, Designation: null, PositionalPatternClause: null,
                PropertyPatternClause.Subpatterns.Count: 0 };
            if (value.Type is not VariantTypeSymbol { IsNullable: true } || !matchesNull && !matchesValue)
                diagnostics.Report("SHP3029", "当前 is 支持可空值的 null、not null 与空属性模式；捕获请使用 switch 表达式。", syntax);
            return new HirVariantTest(value, matchesNull != negated ? 0 : 1, SourceLocation.At(syntax));
        }

        private HirExpression BindCoalesce(BinaryExpressionSyntax syntax)
        {
            var source = BindExpression(syntax.Left);
            if (source.Type is not VariantTypeSymbol { IsNullable: true } type)
            {
                diagnostics.Report("SHP3029", "?? 左侧需要 T?。", syntax.Left);
                return source;
            }
            // The existing variant-switch lowering saves the source once and evaluates only the selected arm.
            var fallback = BindExpression(syntax.Right, IsNull(syntax.Right) ? type : type.ValueType);
            var resultType = fallback.Type == type ? type : type.ValueType;
            RequireType(fallback, resultType, syntax.Right);
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<coalesce>", type, location);
            var payload = new VariableSymbol(frontend.nextVariable++, "<value>", type.ValueType, location);
            var guard = type.ValueType.IsCopy ? null : new VariableSymbol(frontend.nextVariable++, "<value>", type.ValueType, location, ParameterMode.In);
            HirExpression selected = new HirVariable(payload, location);
            if (resultType == type) selected = new HirVariant(type, 1, selected, location);
            return new HirVariantSwitch(source, snapshot,
                [new([new(1, [ScalarDomain(type.ValueType)])], [new(payload, guard, 1)], null, selected),
                 new([new(0, [new(0, 0)])], [], null, fallback)], resultType, location);
        }
    }
}
