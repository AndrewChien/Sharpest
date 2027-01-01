using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListSearch(InvocationExpressionSyntax invocation, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(invocation) is not { } member ||
                member.Identifier.ValueText is not ("IndexOf" or "Contains")) return null;
            var arguments = invocation.ArgumentList.Arguments;
            var element = list.ElementType;
            if (member is not IdentifierNameSyntax || arguments.Count != 1 ||
                arguments[0].NameColon is { Name.Identifier.ValueText: not "item" } ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                element != TypeSymbol.Int && element != TypeSymbol.Byte && element != TypeSymbol.Char && element != TypeSymbol.Bool)
            {
                diagnostics.Report("SHP3015", "List.IndexOf/Contains 当前需要 int/byte/char/bool 元素和单个按值 item 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            var source = MakeView(frontend.SpanOf(element, true), receiver, null, null, invocation);
            var item = BindExpression(arguments[0].Expression, element);
            RequireType(item, element, arguments[0]);
            return new HirIndexOfAny(source, item, null, SourceLocation.At(invocation), ReturnsFound: member.Identifier.ValueText == "Contains");
        }
    }
}
