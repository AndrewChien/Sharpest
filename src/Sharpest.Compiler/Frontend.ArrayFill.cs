using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayFill(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "Array.Fill 当前需要非借用 Copy 元素，不能隐式复制拥有负载。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var range = arguments.Count == 4;
            return new HirSpanFill(arguments[0], arguments[1], location,
                range ? arguments[2] : null, range ? arguments[3] : null, order);
        }
    }
}
