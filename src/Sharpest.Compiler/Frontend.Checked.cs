using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static bool? OverflowContext(SyntaxNode node)
        {
            foreach (var context in node.AncestorsAndSelf())
            {
                if (context.IsKind(SyntaxKind.CheckedExpression) || context.IsKind(SyntaxKind.CheckedStatement)) return true;
                if (context.IsKind(SyntaxKind.UncheckedExpression) || context.IsKind(SyntaxKind.UncheckedStatement)) return false;
            }
            return null;
        }

        private static SyntaxNode CastContext(ExpressionSyntax syntax) => syntax.Parent is CastExpressionSyntax cast ? cast : syntax;
        private static bool IsChecked(SyntaxNode node) => OverflowContext(node) == true;
        private static bool IsUnchecked(SyntaxNode node) => OverflowContext(node) == false;

        private void CheckConstantArithmetic(SyntaxNode syntax)
        {
            if (syntax is not ExpressionSyntax expression || IsUnchecked(syntax)) return;
            var constantInputs = syntax switch
            {
                BinaryExpressionSyntax binary => Constant(binary.Left) is not null && Constant(binary.Right) is not null,
                PrefixUnaryExpressionSyntax unary => Constant(unary.Operand) is not null,
                _ => false
            };
            var nativeInputs = syntax switch
            {
                BinaryExpressionSyntax binary => Constant(binary.Left) is { } left && IntegerTypes.IsNative(left.Type) ||
                    Constant(binary.Right) is { } right && IntegerTypes.IsNative(right.Type),
                PrefixUnaryExpressionSyntax unary => Constant(unary.Operand) is { } operand && IntegerTypes.IsNative(operand.Type),
                _ => false
            };
            if (constantInputs && !nativeInputs && Constant(expression) is null)
                diagnostics.Report("SHP1004", "整数常量运算溢出；需要有效的值或显式 unchecked。", syntax);
        }
    }
}
