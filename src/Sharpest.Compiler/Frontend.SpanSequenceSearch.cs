using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<(SpanTypeSymbol Type, bool Reverse), FunctionSymbol> spanSequenceSearches = [];
    private readonly List<HirFunction> spanSequenceSearchFunctions = [];

    private FunctionSymbol SpanSequenceSearch(SpanTypeSymbol type, bool reverse, FunctionSymbol? equality, SourceLocation location)
    {
        if (spanSequenceSearches.TryGetValue((type, reverse), out var existing)) return existing;
        var source = new VariableSymbol(nextVariable++, "span", type, location);
        var value = new VariableSymbol(nextVariable++, "value", type, location);
        var search = new FunctionSymbol(functions.Count, $"<{(reverse ? "LastIndexOfSequence" : "IndexOfSequence")}:{functions.Count}>",
            "<SpanSequenceSearch>", TypeSymbol.Int, [source, value], location);
        functions.Add(search.FullName, search);
        spanSequenceSearches.Add((type, reverse), search);
        if (ContainsTypeParameter(type)) return search;

        HirVariable Read(VariableSymbol variable) => new(variable, location);
        HirConstant Number(int number) => new(number, TypeSymbol.Int, location);
        HirBinary Int(HirExpression left, BinaryOperator operation, HirExpression right) => new(left, operation, right, TypeSymbol.Int, location);
        HirBinary Compare(HirExpression left, BinaryOperator operation, HirExpression right) => new(left, operation, right, TypeSymbol.Bool, location);
        var input = Read(source);
        var expected = Read(value);
        var length = new HirArrayLength(input, location);
        var count = new HirArrayLength(expected, location);
        var limit = new VariableSymbol(nextVariable++, "limit", TypeSymbol.Int, location);
        var cursor = new VariableSymbol(nextVariable++, "cursor", TypeSymbol.Int, location);
        var first = new VariableSymbol(nextVariable++, "first", type.ElementType, location);
        var tail = new VariableSymbol(nextVariable++, "tail", type, location);
        var hit = new VariableSymbol(nextVariable++, "hit", TypeSymbol.Int, location);
        var position = new VariableSymbol(nextVariable++, "position", TypeSymbol.Int, location);
        var candidates = new HirView(type, input, reverse ? Number(0) : Read(cursor),
            reverse ? Read(cursor) : Int(Read(limit), BinaryOperator.Subtract, Read(cursor)), location);
        var remainder = new HirView(type, input, Int(Read(position), BinaryOperator.Add, Number(1)),
            Int(count, BinaryOperator.Subtract, Number(1)), location);
        var matched = new HirBinary(Compare(count, BinaryOperator.Equal, Number(1)), BinaryOperator.LogicalOr,
            new HirSequenceEqual(remainder, Read(tail), location, equality), TypeSymbol.Bool, location);
        var loop = new HirBlock([
            new HirDeclare(hit, new HirIndexOfAny(candidates, Read(first), null, location, Equality: equality, Reverse: reverse), location),
            new HirIf(Compare(Read(hit), BinaryOperator.Less, Number(0)), new HirReturn(Number(-1), location), null, location),
            new HirDeclare(position, reverse ? Read(hit) : Int(Read(cursor), BinaryOperator.Add, Read(hit)), location),
            new HirIf(matched, new HirReturn(Read(position), location), null, location),
            new HirExpressionStatement(new HirAssign(Read(cursor), reverse ? Read(position) : Int(Read(position), BinaryOperator.Add, Number(1)), location), location)
        ], location);
        var body = new HirBlock([
            new HirIf(Compare(count, BinaryOperator.Equal, Number(0)), new HirReturn(reverse ? length : Number(0), location), null, location),
            new HirIf(Compare(count, BinaryOperator.Greater, length), new HirReturn(Number(-1), location), null, location),
            new HirDeclare(limit, Int(Int(length, BinaryOperator.Subtract, count), BinaryOperator.Add, Number(1)), location),
            new HirDeclare(cursor, reverse ? Read(limit) : Number(0), location),
            new HirDeclare(first, new HirIndex(expected, Number(0), location), location),
            new HirDeclare(tail, new HirView(type, expected, Number(1), Int(count, BinaryOperator.Subtract, Number(1)), location), location),
            new HirWhile(reverse ? Compare(Read(cursor), BinaryOperator.Greater, Number(0)) : Compare(Read(cursor), BinaryOperator.Less, Read(limit)), loop, location),
            new HirReturn(Number(-1), location)
        ], location);
        spanSequenceSearchFunctions.Add(new(search, body));
        return search;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindSpanIndexSearch(HirExpression source, SpanTypeSymbol span, ExpressionSyntax argument,
            FunctionSymbol? equality, bool reverse, SyntaxNode syntax)
        {
            var location = SourceLocation.At(syntax);
            var expression = WithoutParentheses(argument);
            if (expression.IsKind(SyntaxKind.DefaultLiteralExpression) || expression is ImplicitObjectCreationExpressionSyntax)
            {
                diagnostics.Report("SHP3054", "IndexOf／LastIndexOf 的无类型实参不能唯一选择元素或子序列；请显式标注类型。", argument);
                return new HirConstant(-1, TypeSymbol.Int, location);
            }
            var type = frontend.SpanOf(span.ElementType, true);
            var input = BindExpressionCore(argument, HasCollectionBranch(expression) ? type : null);
            if (input.Type is SequenceTypeSymbol)
            {
                if (!span.ElementType.IsCopy || span.ElementType.IsBorrowedValue)
                    diagnostics.Report("SHP3057", "子序列搜索需要非借用 Copy 元素。", syntax);
                var value = ConvertView(input, type, argument);
                RequireType(value, type, argument);
                return new HirCall(frontend.SpanSequenceSearch(type, reverse, equality, location), [source, value], location);
            }
            var item = ConvertExpression(input, argument, span.ElementType);
            RequireType(item, span.ElementType, argument);
            return new HirIndexOfAny(source, item, null, location, Equality: equality, Reverse: reverse);

            static bool HasCollectionBranch(ExpressionSyntax value) => WithoutParentheses(value) switch
            {
                CollectionExpressionSyntax => true,
                ConditionalExpressionSyntax choice => HasCollectionBranch(choice.WhenTrue) || HasCollectionBranch(choice.WhenFalse),
                SwitchExpressionSyntax choice => choice.Arms.Any(arm => HasCollectionBranch(arm.Expression)),
                _ => false
            };
        }
    }
}
