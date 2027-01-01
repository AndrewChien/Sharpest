using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static ScalarPatternRange[] PatternDomain(TypeSymbol type) => type switch
        {
            NamedTypeSymbol { IsTuple: true } tuple => tuple.Fields.SelectMany(field => PatternDomain(field.Type)).ToArray(),
            VariantTypeSymbol { IsNullable: true } nullable => [new(0, 1), .. PatternDomain(nullable.ValueType)],
            SequenceTypeSymbol => [new(0, int.MaxValue)],
            _ => [IsPatternScalar(type) ? ScalarDomain(type) : new(0, 0)]
        };

        private void AddPatternCoverage(PatternCoverage coverage, PatternSyntax pattern, TypeSymbol type, HirExpression test, HirExpression? guard)
        {
            IReadOnlyList<ScalarPatternRange[]>? matches = PatternTruth(test) is { } truth
                ? truth ? [PatternDomain(type)] : [] : PatternBoxes(pattern, type);
            if (!coverage.Add(matches, guard is null or HirConstant { Value: not 0 }))
                diagnostics.Report("SHP3022", "switch 位置分支不可达，模式没有剩余可匹配的选择值。", pattern);
        }

        private static bool? PatternTruth(HirExpression expression) => expression switch
        {
            HirConstant constant when constant.Type == TypeSymbol.Bool => constant.Value != 0,
            HirIsPattern { IsIrrefutable: true } => true,
            HirIsPattern { Matches.Count: 0 } => false,
            HirPatternQuery query => PatternTruth(query.Test),
            HirUnary { Operator: UnaryOperator.Not } unary => PatternTruth(unary.Operand) is { } value ? !value : null,
            HirBinary { Operator: BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr } binary => BinaryTruth(binary),
            _ => null
        };

        private static bool? BinaryTruth(HirBinary binary)
        {
            var left = PatternTruth(binary.Left);
            var right = PatternTruth(binary.Right);
            return binary.Operator == BinaryOperator.LogicalAnd
                ? left == false || right == false ? false : left == true && right == true ? true : null
                : left == true || right == true ? true : left == false && right == false ? false : null;
        }

        private IReadOnlyList<ScalarPatternRange[]>? PatternBoxes(PatternSyntax pattern, TypeSymbol type)
        {
            var domain = PatternDomain(type);
            switch (pattern)
            {
                case ParenthesizedPatternSyntax parentheses: return PatternBoxes(parentheses.Pattern, type);
                case DiscardPatternSyntax or VarPatternSyntax: return [domain];
                case UnaryPatternSyntax unary when unary.IsKind(SyntaxKind.NotPattern):
                    return PatternBoxes(unary.Pattern, type) is { } excluded ? PatternCoverage.Except([domain], excluded) : null;
                case BinaryPatternSyntax binary:
                    var left = PatternBoxes(binary.Left, type);
                    var right = PatternBoxes(binary.Right, type);
                    if (left is null || right is null) return null;
                    return binary.IsKind(SyntaxKind.AndPattern)
                        ? Bounded(left.SelectMany(a => right.Where(b => PatternCoverage.Intersects(a, b))
                            .Select(b => a.Select((range, i) => new ScalarPatternRange(Int128.Max(range.Min, b[i].Min), Int128.Min(range.Max, b[i].Max))).ToArray())))
                        : Bounded(left.Concat(right));
            }
            if (type is VariantTypeSymbol { IsNullable: true } nullable)
            {
                if (pattern is ConstantPatternSyntax constant && IsNull(constant.Expression))
                    return [[new(0, 0), .. PatternDomain(nullable.ValueType)]];
                return PatternBoxes(pattern, nullable.ValueType) is { } payload
                    ? payload.Select(box => (ScalarPatternRange[])[new(1, 1), .. box]).ToArray() : null;
            }
            if (pattern is DeclarationPatternSyntax or TypePatternSyntax) return [domain];
            if (type is SequenceTypeSymbol && pattern is ListPatternSyntax list)
            {
                if (list.Patterns.Any(item => item is not (DiscardPatternSyntax or VarPatternSyntax or
                    SlicePatternSyntax { Pattern: null or DiscardPatternSyntax or VarPatternSyntax }))) return null;
                var hasSlice = list.Patterns.Any(item => item is SlicePatternSyntax);
                var count = list.Patterns.Count - (hasSlice ? 1 : 0);
                return [[new(count, hasSlice ? int.MaxValue : count)]];
            }
            if (pattern is RecursivePatternSyntax { PropertyPatternClause.Subpatterns.Count: > 0 }) return null;
            if (type is NamedTypeSymbol { IsTuple: true } tuple && pattern is RecursivePatternSyntax { PositionalPatternClause: { } positional })
            {
                if (positional.Subpatterns.Count != tuple.Fields.Count) return null;
                IReadOnlyList<ScalarPatternRange[]> product = [Array.Empty<ScalarPatternRange>()];
                for (var i = 0; i < tuple.Fields.Count; i++)
                {
                    var child = PatternBoxes(positional.Subpatterns[i].Pattern, tuple.Fields[i].Type);
                    if (child is null) return null;
                    if (Bounded(product.SelectMany(a => child.Select(b => a.Concat(b).ToArray()))) is not { } next) return null;
                    product = next;
                }
                return product;
            }
            if (pattern is RecursivePatternSyntax { PositionalPatternClause: null, PropertyPatternClause.Subpatterns.Count: 0 }) return [domain];
            if (IsPatternScalar(type)) return BindScalarPattern(pattern, type, [], allowBinding: false).Select(range => new[] { range }).ToArray();
            return null;

            static IReadOnlyList<ScalarPatternRange[]>? Bounded(IEnumerable<ScalarPatternRange[]> boxes)
            {
                var result = boxes.Take(PatternCoverage.MaximumBoxes + 1).ToArray();
                return result.Length > PatternCoverage.MaximumBoxes ? null : result;
            }
        }
    }
}
