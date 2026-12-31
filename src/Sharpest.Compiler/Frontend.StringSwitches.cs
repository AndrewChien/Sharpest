using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirStringDiscriminant BindStringDiscriminant(HirExpression input, IEnumerable<ExpressionSyntax> constants,
            out IReadOnlyDictionary<ExpressionSyntax, int> labels)
        {
            var values = new List<HirStringLiteral>();
            var codes = new Dictionary<string, int>(StringComparer.Ordinal);
            var matches = new Dictionary<ExpressionSyntax, int>();
            foreach (var syntax in constants)
            {
                if (StringConstant(syntax) is not { } text)
                {
                    diagnostics.Report("SHP3020", "字符串模式或 case 标签需要有效的非空引用 UTF-8 字符串常量。", syntax);
                    continue;
                }
                var key = Convert.ToHexString(text.Utf8);
                if (!codes.TryGetValue(key, out var code))
                {
                    code = values.Count + 1;
                    codes.Add(key, code);
                    values.Add(text);
                }
                matches.Add(syntax, code);
            }
            labels = matches;
            return new(input, values, frontend.functions["Sharpest.CompilerRuntime.Text.Operations.Equal"], input.Location);
        }

        private IReadOnlyList<ScalarPatternRange> BindStringPattern(PatternSyntax pattern,
            IReadOnlyDictionary<ExpressionSyntax, int> labels, ScalarPatternRange[] domain)
        {
            switch (pattern)
            {
                case DiscardPatternSyntax or VarPatternSyntax { Designation: DiscardDesignationSyntax }:
                    return domain;
                case ParenthesizedPatternSyntax parentheses:
                    return BindStringPattern(parentheses.Pattern, labels, domain);
                case ConstantPatternSyntax constant:
                    return labels.TryGetValue(constant.Expression, out var code) ? [new(code, code)] : [];
                case UnaryPatternSyntax negated when negated.IsKind(SyntaxKind.NotPattern):
                    return ScalarPatterns.Except(domain, BindStringPattern(negated.Pattern, labels, domain));
                case BinaryPatternSyntax binary:
                    var left = BindStringPattern(binary.Left, labels, domain);
                    var right = BindStringPattern(binary.Right, labels, domain);
                    return binary.IsKind(SyntaxKind.AndPattern) ? ScalarPatterns.Intersect(left, right) : ScalarPatterns.Union(left.Concat(right));
                case TypePatternSyntax typed when frontend.BindType(typed.Type, false, function.Container) == TypeSymbol.String:
                    return domain;
                case DeclarationPatternSyntax { Designation: DiscardDesignationSyntax } declaration when
                    frontend.BindType(declaration.Type, false, function.Container) == TypeSymbol.String:
                    return domain;
                default:
                    diagnostics.Report("SHP3020", "字符串 switch 支持常量、兜底及 not/and/or 模式；字符串捕获和其他模式尚未开放。", pattern);
                    return [];
            }
        }
    }
}
