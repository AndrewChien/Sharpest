using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record TupleComparisonInput(HirExpression? Value,
            IReadOnlyList<TupleComparisonInput>? Elements = null, ExpressionSyntax? Pending = null, ExpressionSyntax? Origin = null);

        private static bool IsTupleValue(TypeSymbol type) => type is NamedTypeSymbol { IsTuple: true } ||
            type is VariantTypeSymbol { IsNullable: true, ValueType: NamedTypeSymbol { IsTuple: true } };

        private static ExpressionSyntax WithoutParentheses(ExpressionSyntax syntax) =>
            syntax is ParenthesizedExpressionSyntax parentheses ? WithoutParentheses(parentheses.Expression) : syntax;

        private TupleComparisonInput BindTupleComparisonInput(ExpressionSyntax syntax)
        {
            syntax = WithoutParentheses(syntax);
            if (syntax is TupleExpressionSyntax tuple)
            {
                _ = frontend.TupleNames(tuple);
                return new(null, tuple.Arguments.Select(a => BindTupleComparisonInput(a.Expression)).ToArray());
            }
            return syntax.IsKind(SyntaxKind.NullLiteralExpression) || syntax.IsKind(SyntaxKind.DefaultLiteralExpression)
                ? new(null, Pending: syntax) : new(BindExpression(syntax), Origin: syntax);
        }

        private HirExpression BindTupleComparison(TupleComparisonInput left, SyntaxKind token,
            TupleComparisonInput right, SyntaxNode syntax, SourceLocation location)
        {
            var snapshots = new List<HirDeclare>();
            // Save every input before testing any tag or comparing any element.
            left = Save(left);
            right = Save(right);
            var result = Compare(left, right, "");
            return new HirTupleComparison(snapshots, result, location);

            TupleComparisonInput Save(TupleComparisonInput input)
            {
                if (input.Elements is { } elements) return input with { Elements = elements.Select(Save).ToArray() };
                if (input.Value is not { } value || value is HirConstant) return input;
                var mode = value.Type.IsCopy ? ParameterMode.Value : ParameterMode.In;
                var variable = new VariableSymbol(frontend.nextVariable++, "<compare>", value.Type, value.Location, mode);
                snapshots.Add(new(variable, mode == ParameterMode.In ? new HirBorrowArgument(value, mode, value.Location) : value, value.Location));
                return input with { Value = new HirVariable(variable, value.Location) };
            }

            TypeSymbol? InputType(TupleComparisonInput input)
            {
                if (input.Value is { } value) return value.Type;
                if (input.Elements is not { } elements) return null;
                var types = elements.Select(InputType).ToArray();
                return types.Any(t => t is null) ? null
                    : frontend.TupleOf(types.Select(t => t!).ToArray(), new string?[types.Length], location);
            }

            TupleComparisonInput Resolve(TupleComparisonInput input, TupleComparisonInput other)
            {
                if (input.Pending is not { } pending) return input;
                var expected = InputType(other);
                if (pending.IsKind(SyntaxKind.NullLiteralExpression) && expected is not VariantTypeSymbol { IsNullable: true } &&
                    expected is not null && (IsScalar(expected) || IsNumeric(expected) || IsTupleValue(expected)))
                    expected = frontend.VariantOf(expected, null, nullable: true);
                return new(BindExpression(pending, expected), Origin: pending);
            }

            HirExpression Compare(TupleComparisonInput first, TupleComparisonInput second, string path)
            {
                if (first.Pending is { } a && second.Pending is { } b && IsNull(a) && IsNull(b))
                    return new HirConstant(token == SyntaxKind.EqualsEqualsToken ? 1 : 0, TypeSymbol.Bool, location);
                first = Resolve(first, second);
                second = Resolve(second, first);
                var firstNullable = first.Value?.Type as VariantTypeSymbol;
                var secondNullable = second.Value?.Type as VariantTypeSymbol;
                if (firstNullable is { IsNullable: true } && IsTupleValue(firstNullable) ||
                    secondNullable is { IsNullable: true } && IsTupleValue(secondNullable))
                {
                    var firstPresent = Present(first);
                    var secondPresent = Present(second);
                    var both = new HirBinary(firstPresent, BinaryOperator.LogicalAnd, secondPresent, TypeSymbol.Bool, location);
                    return new HirConditional(both, Compare(Payload(first), Payload(second), path),
                        new HirBinary(firstPresent, token == SyntaxKind.EqualsEqualsToken ? BinaryOperator.Equal : BinaryOperator.NotEqual,
                            secondPresent, TypeSymbol.Bool, location), location);
                }
                var firstElements = Elements(first);
                var secondElements = Elements(second);
                if (firstElements is not null || secondElements is not null)
                {
                    if (firstElements is null || secondElements is null || firstElements.Count != secondElements.Count)
                    {
                        diagnostics.Report("SHP3052", "元组比较需要数量与嵌套结构匹配的元组操作数。", syntax);
                        return new HirConstant(0, TypeSymbol.Bool, location);
                    }
                    var comparisons = firstElements.Zip(secondElements).Select((p, index) => Compare(p.First, p.Second, path + "/" + index)).ToArray();
                    var op = token == SyntaxKind.EqualsEqualsToken ? BinaryOperator.LogicalAnd : BinaryOperator.LogicalOr;
                    return comparisons.Skip(1).Aggregate(comparisons[0], (result, item) => new HirBinary(result, op, item, TypeSymbol.Bool, location));
                }
                if (BindUserOperator(token, [first.Value!, second.Value!], syntax, [first.Origin, second.Origin], path) is { } userOperator)
                {
                    RequireType(userOperator, TypeSymbol.Bool, syntax);
                    return userOperator;
                }
                return BindBinary(first.Value!, token, second.Value!, syntax, location, path);
            }

            HirExpression Present(TupleComparisonInput input) => input.Value?.Type is VariantTypeSymbol { IsNullable: true }
                ? new HirVariantTest(input.Value, 1, location) : new HirConstant(1, TypeSymbol.Bool, location);

            TupleComparisonInput Payload(TupleComparisonInput input) => input.Value?.Type is VariantTypeSymbol { IsNullable: true }
                ? input with { Value = new HirVariantPeek(input.Value, 1, location) } : input;

            IReadOnlyList<TupleComparisonInput>? Elements(TupleComparisonInput input) => input.Elements ??
                (input.Value?.Type is NamedTypeSymbol { IsTuple: true } tuple
                    ? tuple.Fields.Select(f => new TupleComparisonInput(new HirField(input.Value, f, location), Origin: input.Origin)).ToArray() : null);
        }
    }
}
