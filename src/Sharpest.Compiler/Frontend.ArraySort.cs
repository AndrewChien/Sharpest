using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArraySort(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            var custom = arguments.Count == 2;
            var comparable = custom ? null : ResolveComparable(element);
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "Array.Sort 当前需要非借用 Copy 元素，不能隐式复制拥有负载供比较。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (!custom && !IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !openScalar && comparable is null)
            {
                diagnostics.Report("SHP3045", "Array.Sort 默认顺序需要标量或 IComparable<T> 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var range = arguments.Count == 3;
            return new HirSort(arguments[0], location, custom ? arguments[1] : null, Comparable: comparable,
                Index: range ? arguments[1] : null, Count: range ? arguments[2] : null,
                ArgumentEvaluationOrder: order.Select(position => position == 0 ? -1 : custom ? 2 : position - 1).ToArray());
        }
    }
}
