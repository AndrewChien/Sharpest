using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private enum ConditionalConversion { Identity, TrueToFalse, FalseToTrue, Target }
    private readonly Dictionary<ConditionalExpressionSyntax, ConditionalConversion> conditionalBindings = [];

    private TypeSymbol? ConditionalIdentity(TypeSymbol left, TypeSymbol right, SourceLocation location)
    {
        if (left == right) return left;
        if (left is VariantTypeSymbol { IsNullable: true } first && right is VariantTypeSymbol { IsNullable: true } second)
            return ConditionalIdentity(first.ValueType, second.ValueType, location) is { } payload ? VariantOf(payload, null, nullable: true) : null;
        if (left is not NamedTypeSymbol { IsTuple: true } a || right is not NamedTypeSymbol { IsTuple: true } b || a.Fields.Count != b.Fields.Count)
            return null;
        var elements = a.Fields.Zip(b.Fields).Select(pair => ConditionalIdentity(pair.First.Type, pair.Second.Type, location)).ToArray();
        if (elements.Any(type => type is null)) return null;
        return TupleOf(elements.Select(type => type!).ToArray(), a.TupleNames!.Zip(b.TupleNames!).Select(pair =>
            pair.First == pair.Second ? pair.First : null).ToArray(), location);
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindConditional(ConditionalExpressionSyntax syntax, TypeSymbol? expected)
        {
            var location = SourceLocation.At(syntax);
            var condition = BindCondition(syntax.Condition);
            var elements = new Dictionary<ExpressionSyntax, HirExpression>();
            var branches = new[] { syntax.WhenTrue, syntax.WhenFalse };
            var values = new HirExpression?[2];
            // A borrowed target keeps both source loans instead of moving a chosen owner first.
            if (expected?.IsBorrowedValue == true)
                for (int i = 0; i < 2; i++) values[i] = BindExpression(branches[i], expected);
            else
            {
                for (int i = 0; i < 2; i++)
                    if (!NeedsTarget(branches[i], expected)) values[i] = BindOperand(branches[i], expected ??
                        (values[1 - i]?.Type is DelegateTypeSymbol or VariantTypeSymbol { ValueType: DelegateTypeSymbol } ? values[1 - i]!.Type : null));
                for (int i = 0; i < 2; i++)
                    values[i] ??= BindOperand(branches[i], values[1 - i]?.Type ?? expected);
            }
            var first = values[0]!;
            var second = values[1]!;
            if (!frontend.conditionalBindings.TryGetValue(syntax, out var conversion))
            {
                var identity = frontend.ConditionalIdentity(first.Type, second.Type, location);
                var forward = HasConstructorArgumentConversion(first.Type, second.Type, null);
                var backward = HasConstructorArgumentConversion(second.Type, first.Type, null);
                ConditionalConversion? natural = identity is not null ? ConditionalConversion.Identity
                    : forward && !backward ? ConditionalConversion.TrueToFalse
                    : second.Type is EnumTypeSymbol && EnumOperations.IsZero(Constant(syntax.WhenTrue)) ? ConditionalConversion.TrueToFalse
                    : first.Type is EnumTypeSymbol && EnumOperations.IsZero(Constant(syntax.WhenFalse)) ? ConditionalConversion.FalseToTrue
                    : backward && !forward ? ConditionalConversion.FalseToTrue : null;
                if (expected is not null && natural is null &&
                    Converts(first, syntax.WhenTrue, expected) && Converts(second, syntax.WhenFalse, expected))
                    natural = ConditionalConversion.Target;
                if (natural is null)
                {
                    diagnostics.Report("SHP1004", $"条件分支 {first.Type} 与 {second.Type} 没有唯一公共类型或适用的目标转换。", syntax);
                    return first;
                }
                conversion = natural.Value;
                if (frontend.IsOpenFunction(function)) frontend.conditionalBindings.TryAdd(syntax, conversion);
            }
            var resultType = conversion switch
            {
                ConditionalConversion.Identity => frontend.ConditionalIdentity(first.Type, second.Type, location)!,
                ConditionalConversion.TrueToFalse => second.Type,
                ConditionalConversion.FalseToTrue => first.Type,
                _ => expected!
            };
            first = ConvertOperand(first, syntax.WhenTrue, resultType);
            second = ConvertOperand(second, syntax.WhenFalse, resultType);
            RequireType(first, resultType, syntax.WhenTrue);
            RequireType(second, resultType, syntax.WhenFalse);
            if (resultType == TypeSymbol.Void) diagnostics.Report("SHP1004", "条件表达式不能返回 void。", syntax);
            return new HirConditional(condition, first, second, location);

            bool NeedsTarget(ExpressionSyntax expression, TypeSymbol? hint)
            {
                if (WithoutParentheses(expression) is TupleExpressionSyntax tuple)
                {
                    var target = hint is null ? null : ConstructorTupleTarget(hint);
                    return tuple.Arguments.Select((argument, index) => NeedsTarget(argument.Expression,
                        target is not null && index < target.Fields.Count ? target.Fields[index].Type : null)).Any(value => value);
                }
                return NeedsConstructorArgumentTarget(WithoutParentheses(expression), false, hint is null ? [] : [hint]);
            }

            HirExpression BindOperand(ExpressionSyntax expression, TypeSymbol? hint)
            {
                if (WithoutParentheses(expression) is TupleExpressionSyntax tuple)
                {
                    var target = hint is null ? null : ConstructorTupleTarget(hint);
                    var index = 0;
                    return BindTupleLiteral(tuple, null, (element, _) => BindOperand(element,
                        target is not null && index < target.Fields.Count ? target.Fields[index++].Type : null));
                }
                var input = WithoutParentheses(expression) is ConditionalExpressionSyntax nested
                    ? BindConditional(nested, hint) : BindExpression(expression, NeedsTarget(expression, hint) ? hint : null);
                elements.Add(expression, input);
                return input;
            }

            bool Converts(HirExpression value, ExpressionSyntax expression, TypeSymbol target) =>
                WithoutParentheses(expression) is TupleExpressionSyntax tuple && ConstructorTupleTarget(target) is not null
                    ? HasConstructorTupleConversion(tuple, target, elements)
                    : HasConstructorArgumentConversion(value.Type, target, expression);

            HirExpression ConvertOperand(HirExpression value, ExpressionSyntax expression, TypeSymbol target) =>
                WithoutParentheses(expression) is TupleExpressionSyntax && ConstructorTupleTarget(target) is not null
                    ? BindConstructorTupleExpression(expression, target, elements)
                    : ConvertExpression(value, expression, target, "/conditional");
        }
    }
}
