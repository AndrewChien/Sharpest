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
            if (invocation.ArgumentList.Arguments.Count == 2) return BindComparerBinarySearch(invocation, receiver, member, element);
            var parameter = receiver.Type is ListTypeSymbol ? "item" : "comparable";
            var arguments = invocation.ArgumentList.Arguments;
            if (member is not IdentifierNameSyntax || arguments.Count != 1 ||
                arguments[0].NameColon is { } name && name.Name.Identifier.ValueText != parameter ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                !IsNumeric(element) && element != TypeSymbol.Bool)
            {
                diagnostics.Report(receiver.Type is ListTypeSymbol ? "SHP3015" : "SHP3045",
                    $"BinarySearch 当前需要已支持的数值或 bool 元素和一个按值 {parameter} 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            var source = receiver.Type is SpanTypeSymbol { ReadOnly: true } ? receiver
                : MakeView(frontend.SpanOf(element, true), receiver, null, null, invocation);
            var value = BindExpression(arguments[0].Expression, element);
            RequireType(value, element, arguments[0]);
            return new HirBinarySearch(source, value, SourceLocation.At(invocation));
        }
    }
}
