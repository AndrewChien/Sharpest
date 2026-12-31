using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindStringInterpolation(InterpolatedStringExpressionSyntax syntax,
            Func<ExpressionSyntax, HirExpression>? bindHole = null)
        {
            var parts = new List<HirExpression>();
            foreach (var content in syntax.Contents)
            {
                if (content is InterpolatedStringTextSyntax literal)
                {
                    try
                    {
                        var value = literal.TextToken.ValueText;
                        if (syntax.StringStartToken.Kind() is not (SyntaxKind.InterpolatedSingleLineRawStringStartToken or SyntaxKind.InterpolatedMultiLineRawStringStartToken))
                        {
                            // Restore syntactic brace escapes before decoding the ordinary string escapes.
                            var source = literal.TextToken.Text.Replace("{{", "{").Replace("}}", "}");
                            var start = syntax.StringStartToken.Text.Contains('@') ? "@\"" : "\"";
                            value = ((LiteralExpressionSyntax)SyntaxFactory.ParseExpression(start + source + "\"")).Token.ValueText;
                        }
                        var bytes = new UTF8Encoding(false, true).GetBytes(value);
                        if (bytes.Length != 0) parts.Add(new HirStringLiteral(bytes, SourceLocation.At(literal)));
                    }
                    catch (EncoderFallbackException)
                    {
                        diagnostics.Report("SHP3024", "插值文本包含不成对 UTF-16 代理项；请显式使用 UTF-16 表示。", literal);
                    }
                }
                else if (content is InterpolationSyntax hole)
                {
                    if (hole.AlignmentClause is not null || hole.FormatClause is not null)
                        diagnostics.Report("SHP3030", "基础插值暂不支持对齐、格式说明符或文化转换。", hole);
                    var value = bindHole is null ? BindExpression(hole.Expression) : bindHole(hole.Expression);
                    if (value.Type != TypeSymbol.String && value.Type != TypeSymbol.Int && value.Type != TypeSymbol.Byte &&
                        value.Type != TypeSymbol.Char && value.Type != TypeSymbol.Bool)
                        diagnostics.Report("SHP3030", "基础插值支持 string、int、byte、char 与 bool；不隐式装箱或调用用户 ToString。", hole);
                    parts.Add(value);
                }
            }
            var location = SourceLocation.At(syntax);
            if (parts.All(p => p is HirStringLiteral))
                return new HirStringLiteral(parts.Cast<HirStringLiteral>().SelectMany(p => p.Utf8).ToArray(), location);
            return new HirStringInterpolation(parts, location);
        }
    }
}
