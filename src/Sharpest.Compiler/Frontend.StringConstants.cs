using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirStringLiteral? StringConstant(ExpressionSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            switch (syntax)
            {
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    return (HirStringLiteral)BindExpression(literal);
                case InvocationExpressionSyntax invocation when IsNameOfOperator(invocation):
                    return BindNameOf(invocation);
                case IdentifierNameSyntax or MemberAccessExpressionSyntax:
                    return ResolveConstantValue(syntax) as HirStringLiteral;
                case ParenthesizedExpressionSyntax parentheses:
                    return StringConstant(parentheses.Expression);
                case CastExpressionSyntax { Type: PredefinedTypeSyntax primitive } cast when primitive.Keyword.IsKind(SyntaxKind.StringKeyword):
                    return StringConstant(cast.Expression);
                case CheckedExpressionSyntax context:
                    return StringConstant(context.Expression);
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                    var left = StringConstant(binary.Left);
                    var right = StringConstant(binary.Right);
                    return left is null || right is null ? null : new([..left.Utf8, ..right.Utf8], location);
                case ConditionalExpressionSyntax conditional:
                    var condition = Constant(conditional.Condition, !IsUnchecked(conditional.Condition));
                    var whenTrue = StringConstant(conditional.WhenTrue);
                    var whenFalse = StringConstant(conditional.WhenFalse);
                    return condition?.Type != TypeSymbol.Bool || whenTrue is null || whenFalse is null ? null
                        : (condition.Value != 0 ? whenTrue : whenFalse) with { Location = location };
                case InterpolatedStringExpressionSyntax interpolation:
                    return BindStringInterpolation(interpolation, hole =>
                        (HirExpression?)StringConstant(hole) ?? new HirConstant(0, TypeSymbol.Int, SourceLocation.At(hole))) as HirStringLiteral;
                default: return null;
            }
        }
    }
}
