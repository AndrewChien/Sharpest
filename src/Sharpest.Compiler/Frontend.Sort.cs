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
            var custom = arguments.Count == 1;
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (member is not IdentifierNameSyntax || arguments.Count > 1 ||
                custom && (arguments[0].NameColon is { Name.Identifier.ValueText: not "comparison" } || !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None)) ||
                !custom && !IsNumeric(element) && element != TypeSymbol.Bool && !openScalar)
            {
                diagnostics.Report(list ? "SHP3015" : "SHP3045", "Sort 需要无参数标量默认顺序，或单个按值 comparison 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (custom && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "Sort(comparison) 当前需要非借用 Copy 元素，不能隐式复制拥有元素供按值回调使用。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (receiver.Type is SpanTypeSymbol { ReadOnly: true } || IsReadOnlyPlace(receiver))
                diagnostics.Report(list ? "SHP3006" : "OWN2006", "不能通过只读来源排序元素。", invocation);
            HirExpression? comparison = null;
            if (custom)
            {
                var type = frontend.BuiltinDelegate(false, [element], SourceLocation.At(invocation), comparison: true);
                comparison = BindExpression(arguments[0].Expression, type);
                RequireType(comparison, type, arguments[0]);
            }
            return new HirSort(receiver, SourceLocation.At(invocation), comparison);
        }
    }
}
