using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record SwitchResultBinding(int Source, IReadOnlyList<int> Identities);
    private readonly Dictionary<SwitchExpressionSyntax, SwitchResultBinding> switchResultBindings = [];

    private sealed partial class BodyBinder
    {
        private sealed record SwitchValueInput(ExpressionSyntax Syntax, Scope Scope, List<VariableSymbol> Outputs,
            Dictionary<ExpressionSyntax, HirExpression> Elements, HirExpression? Value);

        private HirExpression BindSwitchArmValue(ExpressionSyntax syntax, List<SwitchValueInput> inputs)
        {
            var elements = new Dictionary<ExpressionSyntax, HirExpression>();
            var value = BindSwitchOperand(syntax, null, elements, inferOnly: true, []);
            inputs.Add(new(syntax, scope, outputLocals, elements, value));
            return value ?? new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }

        private (TypeSymbol Type, HirExpression[] Values) BindSwitchResults(SwitchExpressionSyntax syntax,
            TypeSymbol? expected, IReadOnlyList<SwitchValueInput> inputs)
        {
            var location = SourceLocation.At(syntax);
            TypeSymbol? natural = null;
            var binding = frontend.switchResultBindings.GetValueOrDefault(syntax);
            if (binding is not null)
            {
                if (binding.Source >= 0)
                {
                    natural = inputs[binding.Source].Value!.Type;
                    foreach (var index in binding.Identities)
                        natural = frontend.ConditionalIdentity(natural, inputs[index].Value!.Type, location)!;
                }
            }
            else
            {
                var candidates = Enumerable.Range(0, inputs.Count).Where(index => inputs[index].Value is { } candidate &&
                    inputs.All(input => input.Value is { } value
                        ? HasConstructorArgumentConversion(value.Type, candidate.Type, null)
                        : HasSwitchOperandConversion(input.Syntax, candidate.Type, input.Elements))).ToArray();
                if (candidates.Length != 0)
                {
                    natural = inputs[candidates[0]].Value!.Type;
                    foreach (var index in candidates.Skip(1))
                    {
                        natural = frontend.ConditionalIdentity(natural, inputs[index].Value!.Type, location);
                        if (natural is null) break;
                    }
                    if (natural is not null) binding = new(candidates[0], candidates.Skip(1).ToArray());
                }
            }
            if (natural is not null)
                natural = MergeSwitchResultNames(natural, inputs.Select(input => input.Value?.Type).OfType<TypeSymbol>().ToArray(), location);
            // A switch conversion can target each arm when its natural result cannot convert.
            var target = expected?.IsBorrowedValue == true || expected is not null &&
                (natural is null || !HasConstructorArgumentConversion(natural, expected, null)) ? expected : natural;
            if (target is null)
            {
                diagnostics.Report("SHP1004", "switch 表达式没有唯一自然结果类型或适用的目标转换。", syntax);
                target = inputs.Select(input => input.Value?.Type).FirstOrDefault(type => type is not null) ?? TypeSymbol.Int;
            }
            if (frontend.IsOpenFunction(function))
                frontend.switchResultBindings.TryAdd(syntax, target == natural && binding is not null ? binding : new(-1, []));
            var values = new HirExpression[inputs.Count];
            var previousScope = scope;
            var previousOutputs = outputLocals;
            try
            {
                for (int index = 0; index < inputs.Count; index++)
                {
                    var input = inputs[index];
                    scope = input.Scope;
                    outputLocals = input.Outputs;
                    var value = input.Value ?? BindSwitchOperand(input.Syntax, target, input.Elements, inferOnly: false, [])!;
                    values[index] = WithoutParentheses(input.Syntax) is TupleExpressionSyntax && ConstructorTupleTarget(target) is not null
                        ? BindConstructorTupleExpression(input.Syntax, target, input.Elements)
                        : ConvertExpression(value, input.Syntax, target, "/switch");
                    RequireType(values[index], target, input.Syntax);
                    if (target == TypeSymbol.Void) diagnostics.Report("SHP1004", "switch 表达式不能返回 void。", input.Syntax);
                    PopScope();
                }
            }
            finally { scope = previousScope; outputLocals = previousOutputs; }
            return (target, values);
        }

        private TypeSymbol MergeSwitchResultNames(TypeSymbol target, TypeSymbol[] sources, SourceLocation location)
        {
            if (target is VariantTypeSymbol { IsNullable: true } nullable)
                return frontend.VariantOf(MergeSwitchResultNames(nullable.ValueType, sources.Select(source =>
                    source is VariantTypeSymbol { IsNullable: true } value ? value.ValueType : source).ToArray(), location), null, nullable: true);
            if (target is not NamedTypeSymbol { IsTuple: true } tuple || sources.Length == 0 ||
                sources.Any(source => source is not NamedTypeSymbol { IsTuple: true } other || other.Fields.Count != tuple.Fields.Count))
                return target;
            var tuples = sources.Cast<NamedTypeSymbol>().ToArray();
            return frontend.TupleOf(tuple.Fields.Select((field, index) => MergeSwitchResultNames(field.Type,
                tuples.Select(source => source.Fields[index].Type).ToArray(), location)).ToArray(),
                tuple.Fields.Select((_, index) => tuples.Select(source => source.TupleNames![index]).Distinct().Count() == 1
                    ? tuples[0].TupleNames![index] : null).ToArray(), location);
        }

        private bool HasSwitchOperandConversion(ExpressionSyntax syntax, TypeSymbol target,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            if (elements.TryGetValue(syntax, out var value)) return HasConstructorArgumentConversion(value.Type, target, syntax);
            return WithoutParentheses(syntax) switch
            {
                TupleExpressionSyntax tuple => HasConstructorTupleConversion(tuple, target, elements),
                ConditionalExpressionSyntax conditional => HasConditionalArgumentConversion(conditional, target),
                _ => AcceptsContextualConstructorArgument(syntax, target)
            };
        }

        private HirExpression? BindSwitchOperand(ExpressionSyntax syntax, TypeSymbol? hint,
            Dictionary<ExpressionSyntax, HirExpression> elements, bool inferOnly, HashSet<string> pendingOutputs)
        {
            if (elements.TryGetValue(syntax, out var cached)) return cached;
            var operand = WithoutParentheses(syntax);
            if (operand is TupleExpressionSyntax tuple)
            {
                var target = hint is null ? null : ConstructorTupleTarget(hint);
                var values = tuple.Arguments.Select((argument, index) => BindSwitchOperand(argument.Expression,
                    target is not null && index < target.Fields.Count ? target.Fields[index].Type : null,
                    elements, inferOnly, pendingOutputs)).ToArray();
                if (values.Any(value => value is null)) return null;
                var position = 0;
                return BindTupleLiteral(tuple, null, (_, _) => values[position++]!);
            }
            if (operand is ConditionalExpressionSyntax conditional)
                return inferOnly ? InferConditionalArgument(conditional, elements, pendingOutputs) : BindConditional(conditional, hint);
            var contextual = NeedsConstructorArgumentTarget(operand, false, hint is null ? [] : [hint]);
            if (inferOnly && (contextual || NeedsDelegateTarget(operand) && ResolveConstantValue(operand) is null ||
                operand.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pendingOutputs.Contains(id.Identifier.ValueText))))
            {
                foreach (var name in operand.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
                    pendingOutputs.Add(name.Identifier.ValueText);
                return null;
            }
            var input = BindExpression(syntax, contextual ? hint : null);
            elements.Add(syntax, input);
            return input;
        }
    }
}
