using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record ArgumentShape(int[] Positions, bool Expanded);
    private readonly Dictionary<SyntaxNode, ArgumentShape> argumentShapes = [];

    private bool BindParamsModifier(ParameterSyntax syntax, TypeSymbol type)
    {
        var present = syntax.Modifiers.Any(SyntaxKind.ParamsKeyword);
        if (present && (type is not ArrayTypeSymbol || syntax.Type is null || syntax.Default is not null || syntax.Modifiers.Count != 1 ||
            syntax.Parent?.Parent is AnonymousMethodExpressionSyntax ||
            syntax.Parent is not ParameterListSyntax list || list.Parameters.Last() != syntax))
            diagnostics.Report("SHP3050", "params 需要最后一个按值数组形参，不能与默认值或其他修饰符组合。", syntax);
        return present;
    }

    private sealed partial class BodyBinder
    {
        private IEnumerable<OverloadCandidate> ArgumentCandidates(FunctionSymbol target,
            SeparatedSyntaxList<ArgumentSyntax> supplied, SyntaxNode context, bool extension)
        {
            if (frontend.IsConcreteGenericFunction(function) && frontend.argumentShapes.TryGetValue(context, out var frozen))
            {
                yield return new(target, frozen.Positions, extension, frozen.Expanded);
                yield break;
            }
            if (BindNamedArgumentOrder(target, supplied, context, out var order, extension, reportErrors: false))
                yield return new(target, order ?? Enumerable.Range(0, supplied.Count).ToArray(), extension);
            if (target.Parameters.LastOrDefault()?.IsParams == true &&
                BindNamedArgumentOrder(target, supplied, context, out order, extension, reportErrors: false, expanded: true))
                yield return new(target, order!, extension, Expanded: true);
        }

        private FunctionSymbol RememberArguments(OverloadCandidate candidate, SyntaxNode context)
        {
            if (candidate.Expanded || candidate.Function.Parameters.LastOrDefault()?.IsParams == true)
                frontend.argumentShapes[context] = new(candidate.Positions, candidate.Expanded);
            return candidate.Function;
        }

        private (HirExpression[] Values, int[] Order) BindParamsArguments(FunctionSymbol target,
            SeparatedSyntaxList<ArgumentSyntax> supplied, SyntaxNode context, HirExpression?[] defaults,
            Dictionary<int, HirExpression>? inferred, Dictionary<ExpressionSyntax, HirExpression>? tuples, int offset)
        {
            var shape = frontend.argumentShapes[context];
            var values = new HirExpression[target.Parameters.Count - offset];
            var order = new List<int>();
            var elements = new List<HirExpression>();
            var last = values.Length - 1;
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = shape.Positions[index];
                var parameter = target.Parameters[position + offset];
                var expanded = shape.Expanded && position == last;
                if (expanded) parameter = parameter with { Type = ((ArrayTypeSymbol)parameter.Type).ElementType, IsParams = false };
                var argument = supplied[index];
                var input = inferred?.GetValueOrDefault(index);
                if (input is null && tuples is not null && argument.RefKindKeyword.IsKind(SyntaxKind.None) &&
                    WithoutParentheses(argument.Expression) is TupleExpressionSyntax or CollectionExpressionSyntax)
                    input = BindConstructorTupleExpression(argument.Expression, parameter.Type, tuples);
                var value = BindCallArgument(argument, parameter, input);
                if (expanded)
                {
                    elements.Add(value);
                    if (!order.Contains(position)) order.Add(position);
                }
                else { values[position] = value; order.Add(position); }
            }
            if (shape.Expanded)
            {
                var location = SourceLocation.At(context);
                values[last] = new HirNewArray((ArrayTypeSymbol)target.Parameters[^1].Type,
                    new HirConstant(elements.Count, TypeSymbol.Int, location), elements, location);
                if (!order.Contains(last)) order.Add(last);
            }
            for (var index = 0; index < values.Length; index++)
                if (values[index] is null && defaults[index + offset] is { } fallback)
                {
                    var mode = target.Parameters[index + offset].Mode;
                    values[index] = mode == ParameterMode.Value ? fallback : new HirBorrowArgument(fallback, mode, fallback.Location);
                    order.Add(index);
                }
            return (values, order.ToArray());
        }
    }
}
