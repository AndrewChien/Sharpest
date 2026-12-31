using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal static class ScalarPatterns
{
    public static IReadOnlyList<ScalarPatternRange> Union(IEnumerable<ScalarPatternRange> ranges)
    {
        var result = new List<ScalarPatternRange>();
        foreach (var range in ranges.Where(r => r.Min <= r.Max).OrderBy(r => r.Min))
        {
            if (result.Count > 0 && (long)range.Min <= (long)result[^1].Max + 1)
                result[^1] = new(result[^1].Min, Math.Max(result[^1].Max, range.Max));
            else result.Add(range);
        }
        return result;
    }

    public static IReadOnlyList<ScalarPatternRange> Intersect(IReadOnlyList<ScalarPatternRange> left,
        IReadOnlyList<ScalarPatternRange> right) => Union(from a in left from b in right
            select new ScalarPatternRange(Math.Max(a.Min, b.Min), Math.Min(a.Max, b.Max)));

    public static IReadOnlyList<ScalarPatternRange> Except(IReadOnlyList<ScalarPatternRange> source,
        IReadOnlyList<ScalarPatternRange> removed)
    {
        var result = new List<ScalarPatternRange>();
        foreach (var range in source)
        {
            long start = range.Min;
            foreach (var other in Union(removed))
            {
                if (other.Max < start) continue;
                if (other.Min > range.Max) break;
                if (other.Min > start) result.Add(new((int)start, other.Min - 1));
                start = Math.Max(start, (long)other.Max + 1);
            }
            if (start <= range.Max) result.Add(new((int)start, range.Max));
        }
        return result;
    }

    // Constant patterns have no runtime evaluation. Preserve C#'s checked constant
    // arithmetic, including explicit unchecked subexpressions, independently of
    // the language's unchecked runtime integer operators.
    public static HirConstant? Constant(ExpressionSyntax syntax, bool checkOverflow = true,
        Func<ExpressionSyntax, HirConstant?>? resolve = null, Func<TypeSyntax, EnumTypeSymbol?>? resolveType = null)
    {
        HirConstant? Evaluate(ExpressionSyntax child, bool overflow) => Constant(child, overflow, resolve, resolveType);
        var location = SourceLocation.At(syntax);
        if (resolve?.Invoke(syntax) is { } resolved) return resolved;
        if (syntax is DefaultExpressionSyntax fallback)
        {
            var type = fallback.Type is PredefinedTypeSyntax primitive ? primitive.Keyword.Kind() switch
            {
                SyntaxKind.IntKeyword => TypeSymbol.Int, SyntaxKind.ByteKeyword => TypeSymbol.Byte,
                SyntaxKind.CharKeyword => TypeSymbol.Char, SyntaxKind.BoolKeyword => TypeSymbol.Bool, _ => null
            } : resolveType?.Invoke(fallback.Type);
            return type is null ? null : new(0, type, location);
        }
        if (syntax is LiteralExpressionSyntax literal)
        {
            if (literal.Token.Value is int number) return new(number, TypeSymbol.Int, location);
            if (literal.Token.Value is bool flag) return new(flag ? 1 : 0, TypeSymbol.Bool, location);
            if (literal.Token.Value is char character) return new(character, TypeSymbol.Char, location);
        }
        if (syntax is MemberAccessExpressionSyntax { Expression: PredefinedTypeSyntax intType } member && intType.Keyword.IsKind(SyntaxKind.IntKeyword))
        {
            if (member.Name.Identifier.ValueText == "MinValue") return new(int.MinValue, TypeSymbol.Int, location);
            if (member.Name.Identifier.ValueText == "MaxValue") return new(int.MaxValue, TypeSymbol.Int, location);
        }
        if (syntax is MemberAccessExpressionSyntax { Expression: PredefinedTypeSyntax byteType } byteMember && byteType.Keyword.IsKind(SyntaxKind.ByteKeyword))
        {
            if (byteMember.Name.Identifier.ValueText == "MinValue") return new(0, TypeSymbol.Byte, location);
            if (byteMember.Name.Identifier.ValueText == "MaxValue") return new(255, TypeSymbol.Byte, location);
        }
        if (syntax is ParenthesizedExpressionSyntax parentheses) return Evaluate(parentheses.Expression, checkOverflow);
        if (syntax is MemberAccessExpressionSyntax { Expression: PredefinedTypeSyntax charType } charMember && charType.Keyword.IsKind(SyntaxKind.CharKeyword))
        {
            if (charMember.Name.Identifier.ValueText == "MinValue") return new(0, TypeSymbol.Char, location);
            if (charMember.Name.Identifier.ValueText == "MaxValue") return new(65535, TypeSymbol.Char, location);
        }
        if (syntax is CheckedExpressionSyntax context)
            return Evaluate(context.Expression, context.IsKind(SyntaxKind.CheckedExpression));
        try
        {
            if (syntax is CastExpressionSyntax cast && Evaluate(cast.Expression, checkOverflow) is { } source &&
                (IsInteger(source.Type) || source.Type is EnumTypeSymbol))
            {
                TypeSymbol? target = cast.Type is PredefinedTypeSyntax primitive ? primitive.Keyword.Kind() switch
                {
                    SyntaxKind.IntKeyword => TypeSymbol.Int, SyntaxKind.ByteKeyword => TypeSymbol.Byte,
                    SyntaxKind.CharKeyword => TypeSymbol.Char, _ => null
                } : resolveType?.Invoke(cast.Type);
                var storage = target is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : target;
                if (storage == TypeSymbol.Int) return new(source.Value, target!, location);
                if (storage == TypeSymbol.Byte)
                    return new(checkOverflow ? checked((byte)source.Value) : unchecked((byte)source.Value), target!, location);
                if (storage == TypeSymbol.Char)
                    return new(checkOverflow ? checked((char)source.Value) : unchecked((char)source.Value), target!, location);
            }
            if (syntax is ConditionalExpressionSyntax conditional &&
                Evaluate(conditional.Condition, checkOverflow) is { Type: var conditionType } condition && conditionType == TypeSymbol.Bool &&
                Evaluate(conditional.WhenTrue, checkOverflow) is { } whenTrue && Evaluate(conditional.WhenFalse, checkOverflow) is { } whenFalse)
            {
                var conditionalType = whenTrue.Type;
                if (whenTrue.Type != whenFalse.Type)
                {
                    if (whenTrue.Type is EnumTypeSymbol && EnumOperations.IsZero(whenFalse))
                        conditionalType = whenTrue.Type;
                    else if (whenFalse.Type is EnumTypeSymbol && EnumOperations.IsZero(whenTrue))
                        conditionalType = whenFalse.Type;
                    else
                    {
                        if (!IsInteger(whenTrue.Type) || !IsInteger(whenFalse.Type) ||
                        whenTrue.Type != TypeSymbol.Int && whenFalse.Type != TypeSymbol.Int) return null;
                        conditionalType = TypeSymbol.Int;
                    }
                }
                return new(condition.Value != 0 ? whenTrue.Value : whenFalse.Value, conditionalType, location);
            }
            if (syntax is PrefixUnaryExpressionSyntax unary)
            {
                if (unary.IsKind(SyntaxKind.UnaryMinusExpression) &&
                    unary.Operand is LiteralExpressionSyntax { Token.Value: uint magnitude } && magnitude == 2147483648)
                    return new(int.MinValue, TypeSymbol.Int, location);
                if (Evaluate(unary.Operand, checkOverflow) is not { } operand) return null;
                if (operand.Type is EnumTypeSymbol enumOperand)
                    return unary.IsKind(SyntaxKind.BitwiseNotExpression)
                        ? new(enumOperand.UnderlyingType == TypeSymbol.Byte ? ~operand.Value & 255 : ~operand.Value, enumOperand, location) : null;
                var result = unary.Kind() switch
                {
                    SyntaxKind.UnaryPlusExpression when IsInteger(operand.Type) => operand.Value,
                    SyntaxKind.UnaryMinusExpression when IsInteger(operand.Type) =>
                        checkOverflow ? checked(-operand.Value) : unchecked(-operand.Value),
                    SyntaxKind.BitwiseNotExpression when IsInteger(operand.Type) => ~operand.Value,
                    SyntaxKind.LogicalNotExpression when operand.Type == TypeSymbol.Bool => operand.Value == 0 ? 1 : 0,
                    _ => (int?)null
                };
                return result is { } value ? new(value, IsInteger(operand.Type) ? TypeSymbol.Int : operand.Type, location) : null;
            }
            if (syntax is not BinaryExpressionSyntax binary || Evaluate(binary.Left, checkOverflow) is not { } left ||
                Evaluate(binary.Right, checkOverflow) is not { } right) return null;
            if (left.Type is EnumTypeSymbol || right.Type is EnumTypeSymbol)
                return EnumConstant(left, binary.Kind(), right, checkOverflow, location);
            if (left.Type != right.Type && !(IsInteger(left.Type) && IsInteger(right.Type))) return null;
            int a = left.Value, b = right.Value;
            if (binary.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression)
                return new((a == b) == binary.IsKind(SyntaxKind.EqualsExpression) ? 1 : 0, TypeSymbol.Bool, location);
            if (left.Type == TypeSymbol.Bool)
            {
                var value = binary.Kind() switch
                {
                    SyntaxKind.LogicalAndExpression or SyntaxKind.BitwiseAndExpression => a & b,
                    SyntaxKind.LogicalOrExpression or SyntaxKind.BitwiseOrExpression => a | b,
                    SyntaxKind.ExclusiveOrExpression => a ^ b,
                    _ => (int?)null
                };
                return value is { } flag ? new(flag, TypeSymbol.Bool, location) : null;
            }
            var numberResult = binary.Kind() switch
            {
                SyntaxKind.AddExpression => checkOverflow ? checked(a + b) : unchecked(a + b),
                SyntaxKind.SubtractExpression => checkOverflow ? checked(a - b) : unchecked(a - b),
                SyntaxKind.MultiplyExpression => checkOverflow ? checked(a * b) : unchecked(a * b),
                SyntaxKind.DivideExpression => a / b,
                SyntaxKind.ModuloExpression => a == int.MinValue && b == -1 ? 0 : a % b,
                SyntaxKind.LeftShiftExpression => a << b,
                SyntaxKind.RightShiftExpression => a >> b,
                SyntaxKind.UnsignedRightShiftExpression => unchecked((int)((uint)a >> b)),
                SyntaxKind.BitwiseAndExpression => a & b,
                SyntaxKind.BitwiseOrExpression => a | b,
                SyntaxKind.ExclusiveOrExpression => a ^ b,
                SyntaxKind.LessThanExpression => a < b ? 1 : 0,
                SyntaxKind.LessThanOrEqualExpression => a <= b ? 1 : 0,
                SyntaxKind.GreaterThanExpression => a > b ? 1 : 0,
                SyntaxKind.GreaterThanOrEqualExpression => a >= b ? 1 : 0,
                _ => (int?)null
            };
            var type = binary.Kind() is SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression or
                SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression ? TypeSymbol.Bool : TypeSymbol.Int;
            return numberResult is { } resultValue ? new(resultValue, type, location) : null;
        }
        catch (OverflowException) { return null; }
        catch (DivideByZeroException) { return null; }
    }

    private static HirConstant? EnumConstant(HirConstant left, SyntaxKind syntax, HirConstant right, bool checkOverflow, SourceLocation location)
    {
        var op = syntax switch
        {
            SyntaxKind.AddExpression => BinaryOperator.Add, SyntaxKind.SubtractExpression => BinaryOperator.Subtract,
            SyntaxKind.BitwiseAndExpression => BinaryOperator.BitAnd, SyntaxKind.BitwiseOrExpression => BinaryOperator.BitOr,
            SyntaxKind.ExclusiveOrExpression => BinaryOperator.BitXor, SyntaxKind.EqualsExpression => BinaryOperator.Equal,
            SyntaxKind.NotEqualsExpression => BinaryOperator.NotEqual, SyntaxKind.LessThanExpression => BinaryOperator.Less,
            SyntaxKind.LessThanOrEqualExpression => BinaryOperator.LessOrEqual, SyntaxKind.GreaterThanExpression => BinaryOperator.Greater,
            SyntaxKind.GreaterThanOrEqualExpression => BinaryOperator.GreaterOrEqual, _ => (BinaryOperator?)null
        };
        if (op is null) return null;
        if (op is not (BinaryOperator.Add or BinaryOperator.Subtract))
        {
            if (left.Type is EnumTypeSymbol && EnumOperations.IsZero(right)) right = new(right.Value, left.Type, right.Location);
            if (right.Type is EnumTypeSymbol && EnumOperations.IsZero(left)) left = new(left.Value, right.Type, left.Location);
        }
        if (left.Type is EnumTypeSymbol first && first.UnderlyingType == TypeSymbol.Int && (right.Type == TypeSymbol.Byte || right.Type == TypeSymbol.Char))
            right = new(right.Value, TypeSymbol.Int, right.Location);
        if (right.Type is EnumTypeSymbol second && second.UnderlyingType == TypeSymbol.Int && (left.Type == TypeSymbol.Byte || left.Type == TypeSymbol.Char))
            left = new(left.Value, TypeSymbol.Int, left.Location);
        var type = EnumOperations.Result(left.Type, op.Value, right.Type);
        if (type is null && left.Type is EnumTypeSymbol a && a.UnderlyingType == TypeSymbol.Byte && right.Type == TypeSymbol.Int && right.Value is >= 0 and <= 255)
            type = EnumOperations.Result(left.Type, op.Value, TypeSymbol.Byte);
        if (type is null && right.Type is EnumTypeSymbol b && b.UnderlyingType == TypeSymbol.Byte && left.Type == TypeSymbol.Int && left.Value is >= 0 and <= 255)
            type = EnumOperations.Result(TypeSymbol.Byte, op.Value, right.Type);
        if (type is null) return null;
        int x = left.Value, y = right.Value;
        int value = op.Value switch
        {
            BinaryOperator.Add => checkOverflow ? checked(x + y) : unchecked(x + y),
            BinaryOperator.Subtract => checkOverflow ? checked(x - y) : unchecked(x - y),
            BinaryOperator.BitAnd => x & y, BinaryOperator.BitOr => x | y, BinaryOperator.BitXor => x ^ y,
            BinaryOperator.Equal => x == y ? 1 : 0, BinaryOperator.NotEqual => x != y ? 1 : 0,
            BinaryOperator.Less => x < y ? 1 : 0, BinaryOperator.LessOrEqual => x <= y ? 1 : 0,
            BinaryOperator.Greater => x > y ? 1 : 0, BinaryOperator.GreaterOrEqual => x >= y ? 1 : 0, _ => throw new InvalidOperationException()
        };
        if (type == TypeSymbol.Byte || type is EnumTypeSymbol { UnderlyingType: var backing } && backing == TypeSymbol.Byte)
            value = checkOverflow ? checked((byte)value) : unchecked((byte)value);
        return new(value, type, location);
    }

    private static bool IsInteger(TypeSymbol type) => type == TypeSymbol.Int || type == TypeSymbol.Byte || type == TypeSymbol.Char;
}
