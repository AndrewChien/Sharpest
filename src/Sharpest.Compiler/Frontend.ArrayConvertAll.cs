using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayConvertAll(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            ArrayTypeSymbol resultType, InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            if (!element.IsCopy || element.IsBorrowedValue)
                diagnostics.Report("SHP3057", "Array.ConvertAll 需要非借用 Copy 输入，不能隐式复制拥有元素。", syntax);
            var location = SourceLocation.At(syntax);
            var converted = new HirListConvertAll(arguments[0], arguments[1], frontend.ListOf(resultType.ElementType), location, order);
            // The private list reserves the exact result length; transfer its full buffer.
            return new HirIntoArray(resultType, converted, location);
        }
    }
}
