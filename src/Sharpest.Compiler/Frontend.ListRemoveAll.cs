using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListRemoveAll(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { Identifier.ValueText: "RemoveAll" } member)
                return null;
            var arguments = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || arguments.Count != 1 ||
                arguments[0].NameColon is { Name.Identifier.ValueText: not "match" } ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None))
            {
                diagnostics.Report("SHP3015", "List.RemoveAll 需要单个按值 Predicate<T> match 参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy)
            {
                diagnostics.Report("SHP3057", "List.RemoveAll 当前仅支持 Copy 元素，不能隐式复制拥有元素供按值回调使用。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用批量删除 List 元素。", syntax);
            var type = frontend.BuiltinDelegate(false, [list.ElementType], location, predicate: true);
            var match = BindExpression(arguments[0].Expression, type);
            RequireType(match, type, arguments[0]);
            return new HirListRemoveAll(receiver, match, location);
        }
    }
}
