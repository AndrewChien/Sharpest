using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindSort(InvocationExpressionSyntax invocation, HirExpression? receiver)
        {
            if (receiver?.Type is not (SpanTypeSymbol or ListTypeSymbol) ||
                CalledMember(invocation) is not { Identifier.ValueText: "Sort" } member) return null;
            var element = ((SequenceTypeSymbol)receiver.Type).ElementType;
            var list = receiver.Type is ListTypeSymbol;
            var arguments = invocation.ArgumentList.Arguments;
            if (list && arguments.Count == 3) return BindListRangeSort(invocation, receiver, member, element);
            var custom = arguments.Count == 1;
            var comparable = custom ? null : ResolveComparable(element);
            // The trusted Array facade is checked again with the caller's actual element type.
            var arrayTemplate = frontend.bindingOpenTemplate && element is TypeParameterSymbol && frontend.IsArrayAlgorithm(function, "Sort");
            var openScalar = arrayTemplate || frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (member is not IdentifierNameSyntax || arguments.Count > 1 ||
                custom && (arguments[0].NameColon is { Name.Identifier.ValueText: not ("comparison" or "comparer") } || !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None)) ||
                !custom && !IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !openScalar && comparable is null)
            {
                diagnostics.Report(list ? "SHP3015" : "SHP3045", "Sort 需要标量或 IComparable<T> 默认顺序，或单个按值 comparison／comparer 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (!arrayTemplate && (custom || comparable is not null) && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "Sort 用户比较当前需要非借用 Copy 元素，不能隐式复制拥有元素供按值回调使用。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (receiver.Type is SpanTypeSymbol { ReadOnly: true } || IsReadOnlyPlace(receiver))
                diagnostics.Report(list ? "SHP3006" : "OWN2006", "不能通过只读来源排序元素。", invocation);
            HirExpression? comparison = null;
            FunctionSymbol? compare = null;
            if (custom)
            {
                var type = frontend.BuiltinDelegate(false, [element], SourceLocation.At(invocation), comparison: true);
                var argument = arguments[0];
                var name = argument.NameColon?.Name.Identifier.ValueText;
                var expression = WithoutParentheses(argument.Expression);
                var contextual = name != "comparer" && (name == "comparison" || NeedsConstructorArgumentTarget(expression, false, [type]));
                if (name is null && expression is SwitchExpressionSyntax selection)
                {
                    var natural = InferSwitchArgument(selection, []);
                    comparison = CompleteSwitch(selection, natural ?? type);
                }
                else comparison = BindExpressionCore(expression, contextual ? type : null);
                if (name != "comparison") compare = ResolveSequenceCompare(comparison.Type, element);
                if (name == "comparer" || compare is not null)
                {
                    if (!comparison.Type.IsCopy || comparison.Type.IsBorrowedValue)
                        diagnostics.Report("SHP3057", "Sort 当前需要非借用 Copy 结构体比较器，以按值保留独立状态。", invocation);
                    if (compare is null)
                        diagnostics.Report(list ? "SHP3015" : "SHP3045", "Sort(comparer) 需要名义实现 IComparer<T>.Compare(T x, T y) 的结构体比较器。", invocation);
                }
                else
                {
                    comparison = ConvertExpression(comparison, expression, type);
                    RequireType(comparison, type, argument);
                }
            }
            return new HirSort(receiver, SourceLocation.At(invocation), comparison, compare, comparable);
        }
    }
}
