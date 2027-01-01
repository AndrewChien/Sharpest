using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListPredicateQuery(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { } member ||
                member.Identifier.ValueText is not ("FindIndex" or "Exists" or "TrueForAll" or "Find" or "FindLast" or "FindLastIndex" or "FindAll")) return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var kind = member.Identifier.ValueText switch
            {
                "FindIndex" => ListPredicateQueryKind.FindIndex,
                "Exists" => ListPredicateQueryKind.Exists,
                "TrueForAll" => ListPredicateQueryKind.TrueForAll,
                "Find" => ListPredicateQueryKind.Find,
                "FindLast" => ListPredicateQueryKind.FindLast,
                "FindLastIndex" => ListPredicateQueryKind.FindLastIndex,
                _ => ListPredicateQueryKind.FindAll
            };
            if (member is not IdentifierNameSyntax || supplied.Count < 1 ||
                supplied.Count > (kind is ListPredicateQueryKind.FindIndex or ListPredicateQueryKind.FindLastIndex ? 3 : 1) ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List 谓词查询需要按值 match；FindIndex／FindLastIndex 另支持 startIndex、count 范围重载。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy)
            {
                diagnostics.Report("SHP3057", "List 谓词查询当前仅支持 Copy 元素，不能隐式复制拥有元素供按值回调使用。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if ((kind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast) && !list.ElementType.HasDefaultValue)
            {
                diagnostics.Report("SHP3005", "List.Find／FindLast 的未命中结果需要元素类型具有合法默认值。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var predicate = frontend.BuiltinDelegate(false, [list.ElementType], location, predicate: true);
            string[] names = supplied.Count switch
            {
                1 => ["match"], 2 => ["startIndex", "match"], _ => ["startIndex", "count", "match"]
            };
            var parameters = names.Select((name, index) => new VariableSymbol(-1, name,
                index == names.Length - 1 ? predicate : TypeSymbol.Int, location)).ToArray();
            // Reuse ordinary named-argument shape rules without registering a callable method.
            var signature = new FunctionSymbol(-1, member.Identifier.ValueText, "List", TypeSymbol.Void, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
            {
                diagnostics.Report("SHP3015", "List 谓词查询的参数名、位置或数量不匹配。", syntax);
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
            return new HirListPredicateQuery(receiver, kind, arguments, order, location);
        }
    }
}
