using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindVariantIsPattern(IsPatternExpressionSyntax syntax, HirExpression input, VariantTypeSymbol type)
        {
            var pattern = syntax.Pattern;
            var negated = false;
            while (true)
            {
                if (pattern is ParenthesizedPatternSyntax parentheses) pattern = parentheses.Pattern;
                else if (pattern is UnaryPatternSyntax unary && unary.IsKind(SyntaxKind.NotPattern))
                {
                    negated = !negated;
                    pattern = unary.Pattern;
                }
                else break;
            }
            if (pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any()) CheckIsCaptureScope(syntax);
            var bindings = new List<VariantPatternBinding>();
            var cases = BindVariantPattern(pattern, type, bindings, allowOwnedCaptures: false);
            var tags = type.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
            var impossible = negated ? tags.All(tag => ScalarPatterns.Except(
                [VariantPatternDomain(type, tag)],
                cases.Where(item => item.Tag == tag).SelectMany(item => item.Matches).ToArray()).Count == 0) : cases.Count == 0;
            if (impossible)
                diagnostics.Report("SHP3022", "is 模式不能匹配输入类型的任何值。", syntax.Pattern);
            outputLocals.AddRange(bindings.Select(binding => binding.Variable));
            var location = SourceLocation.At(syntax);
            HirExpression result = new HirVariantIsPattern(input, cases, bindings, location);
            return negated ? new HirUnary(UnaryOperator.Not, result, TypeSymbol.Bool, location) : result;
        }
    }
}
