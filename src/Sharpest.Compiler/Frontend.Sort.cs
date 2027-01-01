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
            var openScalar = frontend.bindingOpenTemplate && element is TypeParameterSymbol { Constraint: TypeParameterConstraint.Unmanaged };
            if (member is not IdentifierNameSyntax || invocation.ArgumentList.Arguments.Count != 0 ||
                !IsNumeric(element) && element != TypeSymbol.Bool && !openScalar)
            {
                diagnostics.Report(list ? "SHP3015" : "SHP3045", "Sort 当前仅支持数值或 bool 元素的无参数默认顺序排序。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (receiver.Type is SpanTypeSymbol { ReadOnly: true } || IsReadOnlyPlace(receiver))
                diagnostics.Report(list ? "SHP3006" : "OWN2006", "不能通过只读来源排序元素。", invocation);
            return new HirSort(receiver, SourceLocation.At(invocation));
        }
    }
}
