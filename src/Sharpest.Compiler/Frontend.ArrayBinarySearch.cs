using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayBinarySearch(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "Array.BinarySearch 当前需要非借用 Copy 元素，不能隐式复制拥有负载供比较。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var comparable = ResolveComparable(element);
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (!IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !openScalar && comparable is null)
            {
                diagnostics.Report("SHP3045", "Array.BinarySearch 默认顺序需要标量或 IComparable<T> 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var range = arguments.Count == 4;
            return new HirBinarySearch(arguments[0], arguments[range ? 3 : 1], location, Comparable: comparable,
                Index: range ? arguments[1] : null, Count: range ? arguments[2] : null,
                ArgumentEvaluationOrder: order.Select(position => position == 0 ? -1 : range ? position - 1 : 2).ToArray());
        }
    }
}
