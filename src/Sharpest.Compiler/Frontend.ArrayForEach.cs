using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayForEach(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            if (!element.IsCopy || element.IsBorrowedValue)
                diagnostics.Report("SHP3057", "Array.ForEach 需要非借用 Copy 元素，不能隐式复制拥有元素供按值回调使用。", syntax);
            return new HirSequenceForEach(arguments[0], arguments[1], order, SourceLocation.At(syntax));
        }
    }
}
