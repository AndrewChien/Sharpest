using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListGetRange(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { Identifier.ValueText: "GetRange" } member)
                return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || supplied.Count != 2 ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List.GetRange 需要按值 int index、count 参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy || list.ElementType.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "List.GetRange 仅支持非借用 Copy 元素，不能隐式克隆拥有负载。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var parameters = new[] { "index", "count" }.Select(name => new VariableSymbol(-1, name, TypeSymbol.Int, location)).ToArray();
            var signature = new FunctionSymbol(-1, "GetRange", "List", list, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
            {
                diagnostics.Report("SHP3015", "List.GetRange 的参数名、位置或数量不匹配。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            order ??= [0, 1];
            var arguments = new HirExpression[2];
            for (var index = 0; index < supplied.Count; index++)
            {
                var value = PromoteByte(BindExpression(supplied[index].Expression, TypeSymbol.Int));
                RequireType(value, TypeSymbol.Int, supplied[index]);
                arguments[order[index]] = value;
            }
            return new HirListGetRange(receiver, arguments, order, location);
        }
    }
}
