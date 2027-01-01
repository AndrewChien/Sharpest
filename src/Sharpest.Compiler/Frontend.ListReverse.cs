using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListReverse(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol || CalledMember(syntax) is not { Identifier.ValueText: "Reverse" } member)
                return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || supplied.Count is not (0 or 2) ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List.Reverse 不接受参数，或接受按值 int index、count 范围参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver))
                diagnostics.Report("SHP3006", "不能通过只读借用反转 List 元素。", syntax);
            if (supplied.Count == 0) return new HirListReverse(receiver, [], [], location);
            var parameters = new[] { "index", "count" }.Select(name => new VariableSymbol(-1, name, TypeSymbol.Int, location)).ToArray();
            var signature = new FunctionSymbol(-1, "Reverse", "List", TypeSymbol.Void, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
            {
                diagnostics.Report("SHP3015", "List.Reverse 的范围参数名、位置或数量不匹配。", syntax);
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
            return new HirListReverse(receiver, arguments, order, location);
        }
    }
}
