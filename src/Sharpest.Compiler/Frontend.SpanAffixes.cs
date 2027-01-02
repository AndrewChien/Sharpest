using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<(SpanTypeSymbol Type, bool Suffix), FunctionSymbol> spanAffixQueries = [];
    private readonly List<HirFunction> spanAffixFunctions = [];

    private FunctionSymbol SpanAffixQuery(SpanTypeSymbol type, bool suffix, FunctionSymbol? equality, SourceLocation location)
    {
        if (spanAffixQueries.TryGetValue((type, suffix), out var existing)) return existing;
        var source = new VariableSymbol(nextVariable++, "span", type, location);
        var value = new VariableSymbol(nextVariable++, "value", type, location);
        var query = new FunctionSymbol(functions.Count, $"<{(suffix ? "EndsWith" : "StartsWith")}:{functions.Count}>",
            "<SpanAffix>", TypeSymbol.Bool, [source, value], location);
        functions.Add(query.FullName, query);
        spanAffixQueries.Add((type, suffix), query);
        // Open callers check the signature; concrete rebinding requests the actual comparison.
        if (!ContainsTypeParameter(type))
        {
            var input = new HirVariable(source, location);
            var expected = new HirVariable(value, location);
            var length = new HirArrayLength(input, location);
            var count = new HirArrayLength(expected, location);
            HirExpression start = suffix ? new HirBinary(length, BinaryOperator.Subtract, count, TypeSymbol.Int, location)
                : new HirConstant(0, TypeSymbol.Int, location);
            var fits = new HirBinary(count, BinaryOperator.LessOrEqual, length, TypeSymbol.Bool, location);
            var slice = new HirView(type, input, start, count, location);
            var equal = new HirSequenceEqual(slice, expected, location, equality);
            var result = new HirBinary(fits, BinaryOperator.LogicalAnd, equal, TypeSymbol.Bool, location);
            spanAffixFunctions.Add(new(query, new HirBlock([new HirReturn(result, location)], location)));
        }
        return query;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? BindSpanAffix(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not SpanTypeSymbol span || CalledMember(syntax) is not { } member ||
                member.Identifier.ValueText is not ("StartsWith" or "EndsWith")) return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var element = span.ElementType;
            var equality = ResolveEquality(element);
            if (member is not IdentifierNameSyntax || supplied.Count != 1 ||
                supplied[0].NameColon is { Name.Identifier.ValueText: not "value" } ||
                !supplied[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                !IsNumeric(element) && element != TypeSymbol.Bool && equality is null)
            {
                diagnostics.Report("SHP3037", "StartsWith／EndsWith 需要标量或 IEquatable<T> 视图和单个按值 value 视图。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "StartsWith／EndsWith 需要非借用 Copy 元素，不能隐式克隆拥有值。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var type = frontend.SpanOf(element, true);
            var source = span.ReadOnly ? receiver : MakeView(type, receiver, null, null, syntax);
            var value = BindExpression(supplied[0].Expression, type);
            RequireType(value, type, supplied[0]);
            var query = frontend.SpanAffixQuery(type, member.Identifier.ValueText == "EndsWith", equality, location);
            return new HirCall(query, [source, value], location);
        }
    }
}
