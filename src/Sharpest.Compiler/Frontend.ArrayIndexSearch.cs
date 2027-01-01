using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayIndexSearch(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax, bool reverse)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "Array.IndexOf／LastIndexOf 当前需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var equality = ResolveEquality(element);
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (!IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !openScalar && equality is null)
            {
                diagnostics.Report("SHP3045", "Array.IndexOf／LastIndexOf 默认相等需要标量、枚举或 IEquatable<T> 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            return new HirListIndexSearch(arguments[0], arguments.Skip(1).ToArray(),
                order.Select(position => position - 1).ToArray(), location, equality, reverse);
        }
    }
}
