using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindListRangeSort(InvocationExpressionSyntax syntax, HirExpression receiver,
            SimpleNameSyntax member, TypeSymbol element)
        {
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            HirExpression Invalid(string message)
            {
                diagnostics.Report("SHP3015", message, syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (member is not IdentifierNameSyntax || supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
                return Invalid("List.Sort 范围形式需要按值 index、count、comparer 参数。");
            var signature = new FunctionSymbol(-1, "Sort", "List", TypeSymbol.Void,
                new[] { "index", "count", "comparer" }.Select(name => new VariableSymbol(-1, name, TypeSymbol.Int, location)).ToArray(), location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
                return Invalid("List.Sort 的范围参数名、位置或数量不匹配。");
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "List.Sort 范围形式需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读来源排序元素。", syntax);
            order ??= [0, 1, 2];
            var comparerSyntax = WithoutParentheses(supplied[Array.IndexOf(order, 2)].Expression);
            var useDefault = comparerSyntax.IsKind(SyntaxKind.NullLiteralExpression) || comparerSyntax.IsKind(SyntaxKind.DefaultLiteralExpression);
            var arguments = new HirExpression?[3];
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                if (position == 2 && useDefault) continue;
                var target = position == 2 ? null : TypeSymbol.Int;
                arguments[position] = BindExpression(supplied[index].Expression, target);
                if (target is not null) RequireType(arguments[position]!, target, supplied[index]);
            }
            var comparer = arguments[2];
            if (comparer is not null && (!comparer.Type.IsCopy || comparer.Type.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "List.Sort 当前需要非借用 Copy 结构体比较器，以按值保留独立状态。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var compare = comparer is null ? null : ResolveSequenceCompare(comparer.Type, element);
            var comparable = useDefault ? ResolveComparable(element) : null;
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (useDefault ? !IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !openScalar && comparable is null : compare is null)
                return Invalid("List.Sort 需要元素默认顺序或名义实现 IComparer<T>.Compare(T x, T y) 的结构体比较器。");
            return new HirSort(receiver, location, comparer, compare, comparable, arguments[0], arguments[1], order);
        }
    }
}
