using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListIndexSearch(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { } member ||
                member.Identifier.ValueText is not ("IndexOf" or "LastIndexOf")) return null;
            var supplied = syntax.ArgumentList.Arguments;
            var reverse = member.Identifier.ValueText == "LastIndexOf";
            // Keep the existing single-argument IndexOf fast path.
            if (!reverse && supplied.Count == 1) return null;
            var location = SourceLocation.At(syntax);
            var element = list.ElementType;
            var equality = ResolveEquality(element);
            if (member is not IdentifierNameSyntax || supplied.Count is < 1 or > 3 ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)) ||
                !IsNumeric(element) && element != TypeSymbol.Bool && equality is null)
            {
                diagnostics.Report("SHP3015", "List.IndexOf／LastIndexOf 需要标量或 IEquatable<T> 元素，以及按值 item[, index[, count]] 参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (equality is not null && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "List 默认相等比较需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            string[] names = supplied.Count switch { 1 => ["item"], 2 => ["item", "index"], _ => ["item", "index", "count"] };
            var parameters = names.Select((name, index) => new VariableSymbol(-1, name, index == 0 ? element : TypeSymbol.Int, location)).ToArray();
            var signature = new FunctionSymbol(-1, member.Identifier.ValueText, "List", TypeSymbol.Int, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
            {
                diagnostics.Report("SHP3015", "List.IndexOf／LastIndexOf 的参数名、位置或数量不匹配。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            var arguments = new HirExpression[supplied.Count];
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                var value = BindExpression(supplied[index].Expression, parameters[position].Type);
                RequireType(value, parameters[position].Type, supplied[index]);
                arguments[position] = value;
            }
            return new HirListIndexSearch(receiver, arguments, order, location, equality, reverse);
        }
    }
}
