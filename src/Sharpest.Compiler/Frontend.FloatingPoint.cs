using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindFloatingBinary(HirExpression left, BinaryOperator op, HirExpression right,
            SyntaxNode syntax, SourceLocation location, string path)
        {
            var type = NumericTypes.BinaryType(left.Type, right.Type)!;
            left = ConvertScalar(left, type, left.Location);
            right = ConvertScalar(right, type, right.Location);
            var comparison = op is BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or
                BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual;
            if (!comparison && op is not (BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply or BinaryOperator.Divide or BinaryOperator.Remainder))
                diagnostics.Report("SHP1004", "浮点类型只支持数值算术与比较，不能用于位运算、移位或逻辑运算。", syntax);
            if (frontend.IsOpenFunction(function)) frontend.predefinedBinaryBindings.TryAdd((syntax, path), type);
            return new HirBinary(left, op, right, comparison ? TypeSymbol.Bool : type, location);
        }

        private HirExpression? BindFloatingCall(InvocationExpressionSyntax invocation)
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax access || access.Expression is not PredefinedTypeSyntax && IsValueReceiver(access.Expression)) return null;
            var type = access.Expression is PredefinedTypeSyntax primitive ? NumericTypes.FromKeyword(primitive.Keyword.Kind())
                : frontend.ResolveType(access.Expression.ToString(), function.Container, access.Expression);
            if (!NumericTypes.IsFloating(type)) return null;
            var name = access.Name.Identifier.ValueText;
            var args = invocation.ArgumentList.Arguments;
            if (FloatingMath.Operation(name) is { } operation)
            {
                var parameter = name is "Abs" or "Sign" ? "value" : "x";
                if (access.Name is not IdentifierNameSyntax || args.Count != 1 ||
                    args[0].NameColon is { } named && named.Name.Identifier.ValueText != parameter ||
                    !args[0].RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    diagnostics.Report("SHP1004", "浮点数学查询需要一个匹配名称的按值实参。", invocation);
                    return new HirConstant(0, type!, SourceLocation.At(invocation));
                }
                var argument = BindExpression(args[0].Expression, type);
                RequireType(argument, type!, args[0]);
                return new HirUnary(operation, argument, operation == UnaryOperator.FloatSign ? TypeSymbol.Int : type!, SourceLocation.At(invocation));
            }
            if (name is not ("IsNaN" or "IsFinite" or "IsInfinity" or "IsPositiveInfinity" or "IsNegativeInfinity" or "IsNegative")) return null;
            if (access.Name is not IdentifierNameSyntax || args.Count != 1 || args[0].NameColon is { } namedArgument && (name != "IsNegative" || namedArgument.Name.Identifier.ValueText != (type == TypeSymbol.Float ? "f" : "d")) || !args[0].RefKindKeyword.IsKind(SyntaxKind.None))
            {
                diagnostics.Report("SHP1004", "浮点分类查询需要一个按值实参。", invocation);
                return new HirConstant(0, TypeSymbol.Bool, SourceLocation.At(invocation));
            }
            var value = BindExpression(args[0].Expression, type);
            RequireType(value, type!, args[0]);
            var location = SourceLocation.At(invocation);
            if (name is "IsPositiveInfinity" or "IsNegativeInfinity")
                return new HirBinary(value, BinaryOperator.Equal, new HirConstant(NumericTypes.Encode(
                    name == "IsPositiveInfinity" ? double.PositiveInfinity : double.NegativeInfinity, type!), type!, location), TypeSymbol.Bool, location);
            return new HirUnary(name == "IsNegative" ? UnaryOperator.FloatIsNegative : name == "IsNaN" ? UnaryOperator.FloatIsNaN : name == "IsFinite"
                ? UnaryOperator.FloatIsFinite : UnaryOperator.FloatIsInfinity, value, TypeSymbol.Bool, location);
        }
    }
}
