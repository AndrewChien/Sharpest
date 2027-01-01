using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private enum ConditionalConversion { Identity, TrueToFalse, FalseToTrue, Target }
    private readonly Dictionary<ConditionalExpressionSyntax, ConditionalConversion> conditionalBindings = [];

    private TypeSymbol? ConditionalIdentity(TypeSymbol left, TypeSymbol right, SourceLocation location)
    {
        if (left == right) return left;
        if (left is ArrayTypeSymbol aArray && right is ArrayTypeSymbol bArray)
            return ConditionalIdentity(aArray.ElementType, bArray.ElementType, location) is { } element ? ArrayOf(element) : null;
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
        private sealed record ConditionalInput(HirExpression Condition, Dictionary<ExpressionSyntax, HirExpression> Elements)
        {
            public HirExpression? Natural { get; set; }
        }
        private readonly Dictionary<ConditionalExpressionSyntax, ConditionalInput> conditionalInputs = [];

        private HirExpression? InferConditionalArgument(ConditionalExpressionSyntax syntax,
            Dictionary<ExpressionSyntax, HirExpression> elements, HashSet<string> pendingOutputs)
        {
            if (syntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pendingOutputs.Contains(id.Identifier.ValueText)))
                return null;
            if (conditionalInputs.TryGetValue(syntax, out var existing)) return existing.Natural;
            var input = new ConditionalInput(BindCondition(syntax.Condition), elements);
            conditionalInputs.Add(syntax, input);
            return input.Natural = BindConditionalCore(syntax, null, inferOnly: true, pendingOutputs);
        }

        private bool HasConditionalArgumentConversion(ConditionalExpressionSyntax syntax, TypeSymbol target)
        {
            if (!conditionalInputs.TryGetValue(syntax, out var input)) return true;
            if (input.Natural is { } natural) return HasConstructorArgumentConversion(natural.Type, target, syntax);
            return Converts(syntax.WhenTrue) && Converts(syntax.WhenFalse);

            bool Converts(ExpressionSyntax expression)
            {
                if (input.Elements.TryGetValue(expression, out var value))
                    return HasConstructorArgumentConversion(value.Type, target, expression);
                if (NeedsDelegateTarget(expression) && ResolveConstantValue(expression) is null &&
                    target is not (DelegateTypeSymbol or VariantTypeSymbol { ValueType: DelegateTypeSymbol })) return false;
                return WithoutParentheses(expression) switch
                {
                    ConditionalExpressionSyntax nested => HasConditionalArgumentConversion(nested, target),
                    TupleExpressionSyntax tuple => HasConstructorTupleConversion(tuple, target, input.Elements),
                    _ => AcceptsContextualConstructorArgument(expression, target)
                };
            }
        }

        private HirExpression BindConditional(ConditionalExpressionSyntax syntax, TypeSymbol? expected) =>
            expected?.IsBorrowedValue != true && conditionalInputs.GetValueOrDefault(syntax)?.Natural is { } natural
                ? natural : BindConditionalCore(syntax, expected, inferOnly: false)!;

        private HirExpression? BindConditionalCore(ConditionalExpressionSyntax syntax, TypeSymbol? expected, bool inferOnly,
            HashSet<string>? pendingOutputs = null)
        {
            var location = SourceLocation.At(syntax);
            conditionalInputs.TryGetValue(syntax, out var prepared);
            var condition = prepared?.Condition ?? BindCondition(syntax.Condition);
            var elements = prepared?.Elements ?? new Dictionary<ExpressionSyntax, HirExpression>();
            var branches = new[] { syntax.WhenTrue, syntax.WhenFalse };
            var values = new HirExpression?[2];
            pendingOutputs ??= [];
            // A borrowed target keeps both source loans instead of moving a chosen owner first.
            if (expected?.IsBorrowedValue == true)
            {
                for (int i = 0; i < 2; i++)
                    if (BindOperand(branches[i], expected) is { } input) values[i] = ConvertExpression(input, branches[i], expected);
            }
            else
            {
                for (int i = 0; i < 2; i++)
                    if (!NeedsTarget(branches[i], expected)) values[i] = BindOperand(branches[i], expected ??
                        (values[1 - i]?.Type is DelegateTypeSymbol or VariantTypeSymbol { ValueType: DelegateTypeSymbol } ? values[1 - i]!.Type : null));
                for (int i = 0; i < 2; i++)
                {
                    if (values[i] is not null) continue;
                    var hint = values[1 - i]?.Type;
                    if (hint is not null && !AcceptsContextualConstructorArgument(branches[i], hint)) hint = null;
                    values[i] = BindOperand(branches[i], hint ?? expected);
                }
            }
            if (values[0] is not { } first || values[1] is not { } second)
            {
                if (inferOnly) return null;
                diagnostics.Report("SHP1004", "条件分支需要一个适用的目标类型。", syntax);
                return values[0] ?? values[1] ?? new HirConstant(0, TypeSymbol.Int, location);
            }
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
                    if (inferOnly) return null;
                    diagnostics.Report("SHP1004", $"条件分支 {first.Type} 与 {second.Type} 没有唯一公共类型或适用的目标转换。", syntax);
                    return first;
                }
                conversion = natural.Value;
                if (frontend.IsOpenFunction(function)) frontend.conditionalBindings.TryAdd(syntax, conversion);
            }
            if (inferOnly && conversion == ConditionalConversion.Target) return null;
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

            HirExpression? BindOperand(ExpressionSyntax expression, TypeSymbol? hint)
            {
                if (elements.TryGetValue(expression, out var cached)) return cached;
                var operand = WithoutParentheses(expression);
                if (operand is TupleExpressionSyntax tuple)
                {
                    var target = hint is null ? null : ConstructorTupleTarget(hint);
                    var inputs = tuple.Arguments.Select((argument, index) => BindOperand(argument.Expression,
                        target is not null && index < target.Fields.Count ? target.Fields[index].Type : null)).ToArray();
                    if (inputs.Any(input => input is null)) return null;
                    var position = 0;
                    return BindTupleLiteral(tuple, null, (_, _) => inputs[position++]!);
                }
                if (operand is ConditionalExpressionSyntax nested)
                    return inferOnly ? InferConditionalArgument(nested, elements, pendingOutputs) : BindConditional(nested, hint);
                if (inferOnly && (hint is null && (NeedsTarget(expression, hint) ||
                        NeedsDelegateTarget(operand) && ResolveConstantValue(operand) is null) ||
                    operand.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pendingOutputs.Contains(id.Identifier.ValueText))))
                {
                    foreach (var name in operand.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
                        pendingOutputs.Add(name.Identifier.ValueText);
                    return null;
                }
                var input = BindExpression(expression, NeedsTarget(expression, hint) ? hint : null);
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
