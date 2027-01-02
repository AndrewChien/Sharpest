using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<SpanTypeSymbol, FunctionSymbol> sequenceComparisons = [];
    private readonly List<HirFunction> sequenceCompareFunctions = [];

    private FunctionSymbol SequenceComparison(SpanTypeSymbol type, FunctionSymbol? comparable, SourceLocation location)
    {
        if (sequenceComparisons.TryGetValue(type, out var existing)) return existing;
        var left = new VariableSymbol(nextVariable++, "span", type, location);
        var right = new VariableSymbol(nextVariable++, "other", type, location);
        var compare = new FunctionSymbol(functions.Count, $"<SequenceCompareTo:{functions.Count}>", "<SequenceCompare>",
            TypeSymbol.Int, [left, right], location);
        functions.Add(compare.FullName, compare);
        sequenceComparisons.Add(type, compare);
        if (ContainsTypeParameter(type)) return compare;

        HirVariable Read(VariableSymbol variable) => new(variable, location);
        HirConstant Number(int number) => new(number, TypeSymbol.Int, location);
        HirBinary Test(HirExpression a, BinaryOperator operation, HirExpression b) => new(a, operation, b, TypeSymbol.Bool, location);
        HirIf ReturnWhen(HirExpression test, int result) => new(test, new HirReturn(Number(result), location), null, location);
        var cursor = new VariableSymbol(nextVariable++, "index", TypeSymbol.Int, location);
        var first = new VariableSymbol(nextVariable++, "left", type.ElementType, location);
        var second = new VariableSymbol(nextVariable++, "right", type.ElementType, location);
        var leftLength = new HirArrayLength(Read(left), location);
        var rightLength = new HirArrayLength(Read(right), location);
        var statements = new List<HirStatement>
        {
            new HirDeclare(first, new HirIndex(Read(left), Read(cursor), location), location),
            new HirDeclare(second, new HirIndex(Read(right), Read(cursor), location), location)
        };
        if (comparable is not null)
        {
            var result = new VariableSymbol(nextVariable++, "comparison", TypeSymbol.Int, location);
            statements.Add(new HirDeclare(result, new HirCall(comparable,
                [new HirBorrowArgument(Read(first), comparable.Parameters[0].Mode, location), Read(second)], location), location));
            statements.Add(new HirIf(Test(Read(result), BinaryOperator.NotEqual, Number(0)), new HirReturn(Read(result), location), null, location));
        }
        else if (type.ElementType == TypeSymbol.Bool)
        {
            statements.Add(new HirIf(Test(Read(first), BinaryOperator.NotEqual, Read(second)),
                new HirReturn(new HirConditional(Read(first), Number(1), Number(-1), location), location), null, location));
        }
        else
        {
            HirExpression a = Read(first), b = Read(second);
            if (type.ElementType is EnumTypeSymbol enumeration)
            {
                a = new HirUnary(UnaryOperator.Identity, a, enumeration.UnderlyingType, location);
                b = new HirUnary(UnaryOperator.Identity, b, enumeration.UnderlyingType, location);
            }
            if (NumericTypes.IsFloating(type.ElementType))
            {
                var aNaN = new HirUnary(UnaryOperator.FloatIsNaN, a, TypeSymbol.Bool, location);
                var bNaN = new HirUnary(UnaryOperator.FloatIsNaN, b, TypeSymbol.Bool, location);
                statements.Add(ReturnWhen(Test(aNaN, BinaryOperator.LogicalAnd, new HirUnary(UnaryOperator.Not, bNaN, TypeSymbol.Bool, location)), -1));
                statements.Add(ReturnWhen(Test(new HirUnary(UnaryOperator.Not, aNaN, TypeSymbol.Bool, location), BinaryOperator.LogicalAnd, bNaN), 1));
            }
            statements.Add(ReturnWhen(Test(a, BinaryOperator.Less, b), -1));
            statements.Add(ReturnWhen(Test(a, BinaryOperator.Greater, b), 1));
        }
        statements.Add(new HirExpressionStatement(new HirAssign(Read(cursor), new HirBinary(Read(cursor), BinaryOperator.Add,
            Number(1), TypeSymbol.Int, location), location), location));
        var body = new HirBlock([
            new HirDeclare(cursor, Number(0), location),
            new HirWhile(Test(Test(Read(cursor), BinaryOperator.Less, leftLength), BinaryOperator.LogicalAnd,
                Test(Read(cursor), BinaryOperator.Less, rightLength)), new HirBlock(statements, location), location),
            ReturnWhen(Test(leftLength, BinaryOperator.Less, rightLength), -1),
            ReturnWhen(Test(leftLength, BinaryOperator.Greater, rightLength), 1),
            new HirReturn(Number(0), location)
        ], location);
        sequenceCompareFunctions.Add(new(compare, body));
        return compare;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? BindSequenceCompare(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not SpanTypeSymbol span || CalledMember(syntax) is not { Identifier.ValueText: "SequenceCompareTo" } member)
                return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var comparable = ResolveComparable(span.ElementType);
            if (member is not IdentifierNameSyntax || supplied.Count != 1 ||
                supplied[0].NameColon is { Name.Identifier.ValueText: not "other" } ||
                !supplied[0].RefKindKeyword.IsKind(SyntaxKind.None) ||
                !IsNumeric(ScalarStorage(span.ElementType)) && span.ElementType != TypeSymbol.Bool && comparable is null)
            {
                diagnostics.Report("SHP3045", "SequenceCompareTo 需要默认顺序或 IComparable<T> 元素视图和单个按值 other 视图。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!span.ElementType.IsCopy || span.ElementType.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "SequenceCompareTo 需要非借用 Copy 元素，不能隐式克隆拥有值。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var type = frontend.SpanOf(span.ElementType, true);
            var source = span.ReadOnly ? receiver : MakeView(type, receiver, null, null, syntax);
            var other = BindExpression(supplied[0].Expression, type);
            RequireType(other, type, supplied[0]);
            return new HirCall(frontend.SequenceComparison(type, comparable, location), [source, other], location);
        }
    }
}
