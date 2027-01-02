using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayClear(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            if (CalledMember(syntax) is GenericNameSyntax)
                diagnostics.Report("SHP1004", "Array.Clear 从数组推断元素类型，不接受显式方法类型实参。", syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "Array.Clear 当前需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var range = arguments.Count == 3;
            // The synthetic default has no source effects; evaluate it after all actual arguments.
            return new HirSpanFill(arguments[0], BindDefault(element, syntax), location,
                range ? arguments[1] : null, range ? arguments[2] : null,
                order.Select(position => position == 0 ? 0 : position + 1).Append(1).ToArray());
        }
    }
}
