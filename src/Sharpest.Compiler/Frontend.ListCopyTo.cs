using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListCopyTo(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { Identifier.ValueText: "CopyTo" } member)
                return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || supplied.Count is not (1 or 2 or 4) ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List.CopyTo 需要 array、array/arrayIndex 或 index/array/arrayIndex/count 按值参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy)
            {
                diagnostics.Report("SHP3057", "List.CopyTo 仅支持 Copy 元素，不能隐式克隆拥有负载。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            string[] names = supplied.Count switch
            {
                1 => ["array"], 2 => ["array", "arrayIndex"], _ => ["index", "array", "arrayIndex", "count"]
            };
            var arrayPosition = supplied.Count == 4 ? 1 : 0;
            var arrayType = frontend.ArrayOf(list.ElementType);
            var parameters = names.Select((name, index) => new VariableSymbol(-1, name,
                index == arrayPosition ? arrayType : TypeSymbol.Int, location)).ToArray();
            var signature = new FunctionSymbol(-1, "CopyTo", "List", TypeSymbol.Void, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
            {
                diagnostics.Report("SHP3015", "List.CopyTo 的参数名、位置或数量不匹配。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            var arguments = new HirExpression[supplied.Count];
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                var value = BindExpression(supplied[index].Expression, parameters[position].Type);
                if (position != arrayPosition) value = PromoteByte(value);
                else if (IsReadOnlyPlace(value))
                    diagnostics.Report("SHP3006", "List.CopyTo 的目标数组必须可写。", supplied[index]);
                RequireType(value, parameters[position].Type, supplied[index]);
                arguments[position] = value;
            }
            return new HirListCopyTo(receiver, arguments, order, location);
        }
    }
}
