using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static ListPredicateQueryKind? ArrayPredicateKind(string name) => name switch
    {
        "Exists" => ListPredicateQueryKind.Exists,
        "TrueForAll" => ListPredicateQueryKind.TrueForAll,
        "Find" => ListPredicateQueryKind.Find,
        "FindLast" => ListPredicateQueryKind.FindLast,
        "FindIndex" => ListPredicateQueryKind.FindIndex,
        "FindLastIndex" => ListPredicateQueryKind.FindLastIndex,
        "FindAll" => ListPredicateQueryKind.FindAll,
        _ => null
    };

    private sealed partial class BodyBinder
    {
        private HirExpression BindArrayPredicateQuery(IReadOnlyList<HirExpression> arguments, IReadOnlyList<int> order,
            InvocationExpressionSyntax syntax, ListPredicateQueryKind kind)
        {
            var element = ((ArrayTypeSymbol)arguments[0].Type).ElementType;
            var location = SourceLocation.At(syntax);
            if (!element.IsCopy || element.IsBorrowedValue)
                diagnostics.Report("SHP3057", "Array 谓词查询需要非借用 Copy 元素。", syntax);
            if (kind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast && !element.HasDefaultValue)
                diagnostics.Report("SHP3005", "Array.Find／FindLast 未命中时需要合法默认值。", syntax);
            var query = new HirListPredicateQuery(arguments[0], kind, arguments.Skip(1).ToArray(),
                order.Select(position => position - 1).ToArray(), location,
                kind == ListPredicateQueryKind.FindAll ? frontend.ListOf(element) : null);
            return kind == ListPredicateQueryKind.FindAll
                ? new HirIntoArray((ArrayTypeSymbol)arguments[0].Type, query, location) : query;
        }
    }
}
