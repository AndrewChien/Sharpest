using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListForEach(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { Identifier.ValueText: "ForEach" } member)
                return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || supplied.Count != 1 ||
                supplied[0].NameColon is { Name.Identifier.ValueText: not "action" } ||
                !supplied[0].RefKindKeyword.IsKind(SyntaxKind.None))
            {
                diagnostics.Report("SHP3015", "List.ForEach 需要单个按值 action 参数，不接受方法类型实参。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy || list.ElementType.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "List.ForEach 需要非借用 Copy 元素，不能隐式复制拥有元素供按值回调使用。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var target = frontend.BuiltinDelegate(true, [list.ElementType], location);
            var action = BindExpression(supplied[0].Expression, target);
            RequireType(action, target, supplied[0]);
            return new HirSequenceForEach(receiver, action, [0, 1], location);
        }
    }
}
