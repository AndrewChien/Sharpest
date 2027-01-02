using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private NamedTypeSymbol? indexValueType, rangeValueType;
    private readonly HashSet<MethodDeclarationSyntax> indexRangeGuards = new(ReferenceEqualityComparer.Instance);

    private static bool NeedsPositionValue(ExpressionSyntax expression)
    {
        while (expression.Parent is ParenthesizedExpressionSyntax parentheses) expression = parentheses;
        if (expression.Parent is RangeExpressionSyntax range) return NeedsPositionValue(range);
        return expression.Parent is not ArgumentSyntax { Parent: BracketedArgumentListSyntax };
    }

    private HirFunction? BindIndexRangeGuard(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!indexRangeGuards.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        HirExpression Read(int index) => new HirVariable(symbol.Parameters[index], location);
        HirExpression Unsigned(int index) => new HirUnary(UnaryOperator.ToUInt32, Read(index), TypeSymbol.UInt, location);
        HirExpression Test(HirExpression a, BinaryOperator operation, HirExpression b) => new HirBinary(a, operation, b, TypeSymbol.Bool, location);
        var indexGuard = symbol.Parameters.Count == 1;
        var invalid = indexGuard ? Test(Read(0), BinaryOperator.Less, new HirConstant(0, TypeSymbol.Int, location))
            : Test(Test(Unsigned(1), BinaryOperator.Greater, Unsigned(2)), BinaryOperator.LogicalOr,
                Test(Unsigned(0), BinaryOperator.Greater, Unsigned(1)));
        var guard = new HirExpressionStatement(new HirUnary(UnaryOperator.PanicIfTrue, invalid, TypeSymbol.Bool, location), location);
        var result = indexGuard ? Read(0) : new HirBinary(Read(1), BinaryOperator.Subtract, Read(0), TypeSymbol.Int, location);
        return new(symbol, new HirBlock([guard, new HirReturn(result, location)], location));
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindIndexValue(ExpressionSyntax syntax)
        {
            if (frontend.indexValueType is not { } type) return MissingRangeType(syntax, "Index");
            var value = BindExpression(syntax, TypeSymbol.Int);
            RequireType(value, TypeSymbol.Int, syntax);
            return new HirNewStruct(type, [], SourceLocation.At(syntax),
                new HirCall(frontend.constructors[type][0], [value, new HirConstant(1, TypeSymbol.Bool, value.Location)], value.Location));
        }

        private HirExpression BindRangeValue(RangeExpressionSyntax syntax)
        {
            if (frontend.rangeValueType is not { } type || frontend.indexValueType is not { } index)
                return MissingRangeType(syntax, "Range／Index");
            HirExpression Endpoint(ExpressionSyntax? endpoint, bool end)
            {
                if (endpoint is null) return new HirNewStruct(index,
                    [new(index.Fields[0], new HirConstant(end ? -1 : 0, TypeSymbol.Int, SourceLocation.At(syntax)))], SourceLocation.At(syntax));
                var value = BindExpression(endpoint, index);
                RequireType(value, index, endpoint);
                return value;
            }
            return new HirNewStruct(type, [], SourceLocation.At(syntax),
                new HirCall(frontend.constructors[type][0], [Endpoint(syntax.LeftOperand, false), Endpoint(syntax.RightOperand, true)], SourceLocation.At(syntax)));
        }

        private HirExpression MissingRangeType(ExpressionSyntax syntax, string name)
        {
            diagnostics.Report("SHP3013", $"范围语法需要内建 System.{name}；同名源码类型不能取得内建位置表示。", syntax);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }
    }
}
