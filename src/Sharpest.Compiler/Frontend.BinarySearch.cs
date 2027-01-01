using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindBinarySearch(InvocationExpressionSyntax invocation, HirExpression? receiver)
        {
            if (receiver?.Type is not (SpanTypeSymbol or ListTypeSymbol) ||
                CalledMember(invocation) is not { Identifier.ValueText: "BinarySearch" } member) return null;
            var element = ((SequenceTypeSymbol)receiver.Type).ElementType;
            if (invocation.ArgumentList.Arguments.Count == 2 ||
                receiver.Type is ListTypeSymbol && invocation.ArgumentList.Arguments.Count == 4)
                return BindComparerBinarySearch(invocation, receiver, member, element);
            var parameter = receiver.Type is ListTypeSymbol ? "item" : "comparable";
            var arguments = invocation.ArgumentList.Arguments;
            var comparable = ResolveComparable(element);
            var arrayFacade = frontend.IsArrayAlgorithm(function, "BinarySearch");
            var arrayTemplate = arrayFacade && frontend.bindingOpenTemplate && element is TypeParameterSymbol;
            if (member is not IdentifierNameSyntax || arguments.Count != 1 ||
                arguments[0].NameColon is { } name && name.Name.Identifier.ValueText != parameter ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                !IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && !arrayTemplate && comparable is null)
            {
                diagnostics.Report(receiver.Type is ListTypeSymbol ? "SHP3015" : "SHP3045",
                    $"BinarySearch 需要标量或 IComparable<T> 默认顺序和一个按值 {parameter} 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (!arrayTemplate && comparable is not null && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "BinarySearch 默认比较需要非借用 Copy 元素。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            var source = receiver.Type is SpanTypeSymbol { ReadOnly: true } ? receiver
                : MakeView(frontend.SpanOf(element, true), receiver, null, null, invocation);
            var value = BindExpression(arguments[0].Expression, element);
            RequireType(value, element, arguments[0]);
            return new HirBinarySearch(source, value, SourceLocation.At(invocation), Comparable: comparable, NeedleReceiver: receiver.Type is SpanTypeSymbol && !arrayFacade);
        }
    }
}
