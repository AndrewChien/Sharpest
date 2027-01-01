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
                member.Identifier.ValueText is not ("IndexOf" or "Contains" or "Remove")) return null;
            var arguments = invocation.ArgumentList.Arguments;
            var element = list.ElementType;
            var equality = ResolveEquality(element);
            if (member is not IdentifierNameSyntax || arguments.Count != 1 ||
                arguments[0].NameColon is { Name.Identifier.ValueText: not "item" } ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                !IsNumeric(element) && element != TypeSymbol.Bool && equality is null)
            {
                diagnostics.Report("SHP3015", "List.IndexOf/Contains/Remove 需要标量或 IEquatable<T> 元素和单个按值 item 参数。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (equality is not null && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "List 默认相等比较需要非借用 Copy 元素。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            var remove = member.Identifier.ValueText == "Remove";
            if (remove && IsReadOnlyPlace(receiver))
                diagnostics.Report("SHP3006", "不能通过只读借用删除 List 元素。", invocation);
            var source = remove ? receiver : MakeView(frontend.SpanOf(element, true), receiver, null, null, invocation);
            var item = BindExpression(arguments[0].Expression, element);
            RequireType(item, element, arguments[0]);
            return remove ? new HirListRemove(receiver, item, SourceLocation.At(invocation), equality)
                : new HirIndexOfAny(source, item, null, SourceLocation.At(invocation), ReturnsFound: member.Identifier.ValueText == "Contains", Equality: equality);
        }
    }
}
