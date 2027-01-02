using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayCopy(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var targetPosition = arguments.Count == 3 ? 1 : 2;
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            if (CalledMember(syntax) is GenericNameSyntax)
                diagnostics.Report("SHP1004", "Array.Copy 从数组推断元素类型，不接受显式方法类型实参。", syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
                diagnostics.Report("SHP3057", "Array.Copy 需要非借用 Copy 元素，不能隐式克隆拥有负载。", syntax);
            if (IsReadOnlyPlace(arguments[targetPosition]))
                diagnostics.Report("SHP3006", "Array.Copy 的目标数组必须可写。", syntax);
            return new HirArrayCopy(arguments, order, SameStablePlace(arguments[0], arguments[targetPosition]), SourceLocation.At(syntax));
        }
    }
}
