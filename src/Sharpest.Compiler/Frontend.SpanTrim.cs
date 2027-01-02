using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private enum TrimInput { Whitespace, Element, Set, CharSet }
    private readonly Dictionary<(SpanTypeSymbol Type, string Name, TrimInput Input), FunctionSymbol> spanTrimmers = [];
    private readonly List<HirFunction> spanTrimFunctions = [];

    private FunctionSymbol SpanTrimmer(SpanTypeSymbol type, string name, TrimInput kind, FunctionSymbol? equality, SourceLocation location)
    {
        if (spanTrimmers.TryGetValue((type, name, kind), out var existing)) return existing;
        var source = new VariableSymbol(nextVariable++, "span", type, location);
        var trim = kind == TrimInput.Whitespace ? null : new VariableSymbol(nextVariable++, "trim",
            kind == TrimInput.Element ? type.ElementType : SpanOf(type.ElementType, true), location);
        var function = new FunctionSymbol(functions.Count, $"<{name}:{functions.Count}>", "<SpanTrim>", type,
            trim is null ? [source] : [source, trim], location) { BorrowReturnSources = [new(0, [])] };
        functions.Add(function.FullName, function);
        spanTrimmers.Add((type, name, kind), function);
        if (ContainsTypeParameter(type)) return function;

        HirVariable Read(VariableSymbol variable) => new(variable, location);
        HirConstant Number(int number) => new(number, TypeSymbol.Int, location);
        HirBinary Int(HirExpression a, BinaryOperator operation, HirExpression b) => new(a, operation, b, TypeSymbol.Int, location);
        HirBinary Test(HirExpression a, BinaryOperator operation, HirExpression b) => new(a, operation, b, TypeSymbol.Bool, location);
        var start = new VariableSymbol(nextVariable++, "start", TypeSymbol.Int, location);
        var end = new VariableSymbol(nextVariable++, "end", TypeSymbol.Int, location);
        HirExpression Matches(HirExpression index)
        {
            if (kind == TrimInput.Whitespace) return Whitespace(new HirIndex(Read(source), index, location));
            var value = kind == TrimInput.Element
                ? (HirExpression)new HirIndexOfAny(new HirView(SpanOf(type.ElementType, true), Read(source), index, Number(1), location),
                    Read(trim!), null, location, ReturnsFound: true, Equality: equality)
                : new HirIndexOfAny(Read(trim!), new HirIndex(Read(source), index, location), null, location, ReturnsFound: true, Equality: equality);
            return kind == TrimInput.CharSet
                ? new HirConditional(Test(new HirArrayLength(Read(trim!), location), BinaryOperator.Equal, Number(0)),
                    Whitespace(new HirIndex(Read(source), index, location)), value, location)
                : value;
        }
        HirExpression Whitespace(HirExpression character)
        {
            var value = new HirUnary(UnaryOperator.WidenChar, character, TypeSymbol.Int, location);
            HirExpression result = Test(value, BinaryOperator.Equal, Number(0x20));
            foreach (var (first, last) in new[] { (0x09, 0x0d), (0x85, 0x85), (0xa0, 0xa0), (0x1680, 0x1680),
                (0x2000, 0x200a), (0x2028, 0x2029), (0x202f, 0x202f), (0x205f, 0x205f), (0x3000, 0x3000) })
            {
                var match = first == last ? (HirExpression)Test(value, BinaryOperator.Equal, Number(first))
                    : Test(Test(value, BinaryOperator.GreaterOrEqual, Number(first)), BinaryOperator.LogicalAnd, Test(value, BinaryOperator.LessOrEqual, Number(last)));
                result = Test(result, BinaryOperator.LogicalOr, match);
            }
            return result;
        }
        var statements = new List<HirStatement>
        {
            new HirDeclare(start, Number(0), location),
            new HirDeclare(end, new HirArrayLength(Read(source), location), location)
        };
        if (name != "TrimEnd")
            statements.Add(new HirWhile(Test(Test(Read(start), BinaryOperator.Less, Read(end)), BinaryOperator.LogicalAnd, Matches(Read(start))),
                new HirExpressionStatement(new HirAssign(Read(start), Int(Read(start), BinaryOperator.Add, Number(1)), location), location), location));
        if (name != "TrimStart")
            statements.Add(new HirWhile(Test(Test(Read(end), BinaryOperator.Greater, Read(start)), BinaryOperator.LogicalAnd,
                Matches(Int(Read(end), BinaryOperator.Subtract, Number(1)))),
                new HirExpressionStatement(new HirAssign(Read(end), Int(Read(end), BinaryOperator.Subtract, Number(1)), location), location), location));
        statements.Add(new HirReturn(new HirView(type, Read(source), Read(start), Int(Read(end), BinaryOperator.Subtract, Read(start)), location), location));
        spanTrimFunctions.Add(new(function, new HirBlock(statements, location)));
        return function;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? BindSpanTrim(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not SpanTypeSymbol span || CalledMember(syntax) is not { } member ||
                member.Identifier.ValueText is not ("Trim" or "TrimStart" or "TrimEnd")) return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var name = supplied.Count == 1 ? supplied[0].NameColon?.Name.Identifier.ValueText : null;
            var charOverload = span.ReadOnly && span.ElementType == TypeSymbol.Char;
            if (member is not IdentifierNameSyntax || supplied.Count > 1 ||
                supplied.Count == 0 && span.ElementType != TypeSymbol.Char ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)) ||
                name is not (null or "trimElement" or "trimElements") && !(charOverload && name is "trimChar" or "trimChars"))
            {
                diagnostics.Report("SHP3045", "Trim／TrimStart／TrimEnd 需要单个按值 trimElement／trimElements；char 另支持空白形式。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var kind = TrimInput.Whitespace;
            HirExpression? input = null;
            FunctionSymbol? equality = null;
            if (supplied.Count == 1)
            {
                var argument = supplied[0].Expression;
                var expression = WithoutParentheses(argument);
                var scalarName = name is "trimElement" or "trimChar";
                var setName = name is "trimElements" or "trimChars";
                if (name is null && (expression.IsKind(SyntaxKind.DefaultLiteralExpression) || expression is ImplicitObjectCreationExpressionSyntax))
                {
                    diagnostics.Report("SHP3054", "Trim 的无类型实参不能唯一选择元素或集合；请显式标注类型或参数名。", argument);
                    return new HirConstant(0, TypeSymbol.Int, location);
                }
                var set = frontend.SpanOf(span.ElementType, true);
                input = BindExpressionCore(argument, scalarName ? span.ElementType : setName || HasCollectionBranch(expression) ? set : null);
                if (!scalarName && (setName || input.Type is SequenceTypeSymbol))
                {
                    input = ConvertView(input, set, argument);
                    RequireType(input, set, argument);
                    kind = charOverload && name != "trimElements" ? TrimInput.CharSet : TrimInput.Set;
                }
                else
                {
                    input = ConvertExpression(input, argument, span.ElementType);
                    RequireType(input, span.ElementType, argument);
                    kind = TrimInput.Element;
                }
                equality = ResolveEquality(span.ElementType);
                if (!IsNumeric(span.ElementType) && span.ElementType != TypeSymbol.Bool && equality is null)
                    diagnostics.Report("SHP3045", "Trim 元素需要标量或名义 IEquatable<T> 默认相等。", syntax);
                if (!span.ElementType.IsCopy || span.ElementType.IsBorrowedValue)
                    diagnostics.Report("SHP3057", "Trim 元素需要非借用 Copy，不能隐式克隆拥有值。", syntax);
            }
            var function = frontend.SpanTrimmer(span, member.Identifier.ValueText, kind, equality, location);
            return new HirCall(function, input is null ? [receiver] : [receiver, input], location);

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
