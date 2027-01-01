using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal static class ScalarPatterns
{
    public static ScalarPatternRange Domain(TypeSymbol type) => type is EnumTypeSymbol enumeration ? Domain(enumeration.UnderlyingType)
        : NumericTypes.IsFloating(type) ? FloatingPatterns.Domain(type)
        : type == TypeSymbol.Bool ? new(0, 1) : new(IntegerTypes.Minimum(type), IntegerTypes.Maximum(type));

    public static Int128 Value(long bits, TypeSymbol type) => NumericTypes.IsFloating(type) ? FloatingPatterns.Key(bits, type)
        : IntegerTypes.Value(bits, type);

    public static Int128 ConstantKey(HirConstant constant, TypeSymbol type) => NumericTypes.IsFloating(type)
        ? FloatingPatterns.Key(NumericTypes.Convert(constant.Value, constant.Type, type), type) : IntegerTypes.Value(constant.Value, constant.Type);

    public static bool IsIntMinimumLiteral(LiteralExpressionSyntax literal) =>
        literal.Token.Text.All(character => char.IsAsciiDigit(character) || character == '_');

    public static bool IsLongMinimumLiteral(LiteralExpressionSyntax literal) =>
        literal.Token.Text.TrimEnd('l', 'L').All(character => char.IsAsciiDigit(character) || character == '_');

    public static IReadOnlyList<ScalarPatternRange> Union(IEnumerable<ScalarPatternRange> ranges)
    {
        var result = new List<ScalarPatternRange>();
        foreach (var range in ranges.Where(r => r.Min <= r.Max).OrderBy(r => r.Min))
        {
            if (result.Count > 0 && (range.Min <= result[^1].Max || result[^1].Max != Int128.MaxValue && range.Min == result[^1].Max + 1))
                result[^1] = new(result[^1].Min, Int128.Max(result[^1].Max, range.Max));
            else result.Add(range);
        }
        return result;
    }

    public static IReadOnlyList<ScalarPatternRange> Intersect(IReadOnlyList<ScalarPatternRange> left,
        IReadOnlyList<ScalarPatternRange> right) => Union(from a in left from b in right
            select new ScalarPatternRange(Int128.Max(a.Min, b.Min), Int128.Min(a.Max, b.Max)));

    public static IReadOnlyList<ScalarPatternRange> Except(IReadOnlyList<ScalarPatternRange> source,
        IReadOnlyList<ScalarPatternRange> removed)
    {
        var result = new List<ScalarPatternRange>();
        foreach (var range in source)
        {
            Int128 start = range.Min;
            bool exhausted = false;
            foreach (var other in Union(removed))
            {
                if (other.Max < start) continue;
                if (other.Min > range.Max) break;
                if (other.Min > start) result.Add(new(start, other.Min - 1));
                if (other.Max >= range.Max) { exhausted = true; break; }
                start = Int128.Max(start, other.Max + 1);
            }
            if (!exhausted && start <= range.Max) result.Add(new(start, range.Max));
        }
        return result;
    }

    // Constant patterns have no runtime evaluation. Preserve C#'s checked constant
    // arithmetic, including explicit unchecked subexpressions, independently of
    // the language's unchecked runtime integer operators.
    public static HirConstant? Constant(ExpressionSyntax syntax, bool checkOverflow = true,
        Func<ExpressionSyntax, HirConstant?>? resolve = null, Func<TypeSyntax, TypeSymbol?>? resolveType = null)
    {
        HirConstant? Evaluate(ExpressionSyntax child, bool overflow) => Constant(child, overflow, resolve, resolveType);
        var location = SourceLocation.At(syntax);
        if (resolve?.Invoke(syntax) is { } resolved) return resolved;
        if (syntax is DefaultExpressionSyntax fallback)
        {
            var type = fallback.Type is PredefinedTypeSyntax primitive
                ? primitive.Keyword.IsKind(SyntaxKind.BoolKeyword) ? TypeSymbol.Bool : NumericTypes.FromKeyword(primitive.Keyword.Kind())
                : resolveType?.Invoke(fallback.Type);
            return type is null ? null : new(0, type, location);
        }
        if (syntax is SizeOfExpressionSyntax { Type: PredefinedTypeSyntax sizeType })
        {
            var type = sizeType.Keyword.IsKind(SyntaxKind.BoolKeyword) ? TypeSymbol.Bool : NumericTypes.FromKeyword(sizeType.Keyword.Kind());
            return type is null ? null : new(TargetLayout.Get(type).Size, TypeSymbol.Int, location);
        }
        if (syntax is LiteralExpressionSyntax literal)
        {
            if (literal.Token.Value is int number) return new(number, TypeSymbol.Int, location);
            if (literal.Token.Value is uint unsigned) return new(unchecked((int)unsigned), TypeSymbol.UInt, location);
            if (literal.Token.Value is long wide) return new(wide, TypeSymbol.Long, location);
            if (literal.Token.Value is ulong unsignedWide) return new(unchecked((long)unsignedWide), TypeSymbol.ULong, location);
            if (literal.Token.Value is float single) return new(NumericTypes.Encode(single, TypeSymbol.Float), TypeSymbol.Float, location);
            if (literal.Token.Value is double real) return new(NumericTypes.Encode(real, TypeSymbol.Double), TypeSymbol.Double, location);
            if (literal.Token.Value is bool flag) return new(flag ? 1 : 0, TypeSymbol.Bool, location);
            if (literal.Token.Value is char character) return new(character, TypeSymbol.Char, location);
        }
        if (syntax is MemberAccessExpressionSyntax { Expression: TypeSyntax memberType } member &&
            (memberType is PredefinedTypeSyntax predefined ? NumericTypes.FromKeyword(predefined.Keyword.Kind()) : resolveType?.Invoke(memberType)) is { } integer)
        {
            if (NumericTypes.IsFloating(integer))
                return NumericTypes.Member(integer, member.Name.Identifier.ValueText) is { } bits ? new(bits, integer, location) : null;
            if (!IntegerTypes.IsInteger(integer) || IntegerTypes.IsNative(integer)) return null;
            if (member.Name.Identifier.ValueText == "MinValue") return new(IntegerTypes.Truncate(IntegerTypes.Minimum(integer), integer), integer, location);
            if (member.Name.Identifier.ValueText == "MaxValue") return new(IntegerTypes.Truncate(IntegerTypes.Maximum(integer), integer), integer, location);
        }
        if (syntax is ParenthesizedExpressionSyntax parentheses) return Evaluate(parentheses.Expression, checkOverflow);
        if (syntax is CheckedExpressionSyntax context)
            return Evaluate(context.Expression, context.IsKind(SyntaxKind.CheckedExpression));
        try
        {
            if (syntax is CastExpressionSyntax cast && Evaluate(cast.Expression, checkOverflow) is { } source &&
                (NumericTypes.IsNumeric(source.Type) || source.Type is EnumTypeSymbol))
            {
                TypeSymbol? target = cast.Type is PredefinedTypeSyntax primitive
                    ? NumericTypes.FromKeyword(primitive.Keyword.Kind()) : resolveType?.Invoke(cast.Type);
                var storage = target is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : target;
                if (storage is not null && NumericTypes.IsNumeric(storage))
                {
                    if (NumericTypes.IsFloating(source.Type) || NumericTypes.IsFloating(storage))
                    {
                        long converted;
                        try { converted = NumericTypes.Convert(source.Value, source.Type, storage, true); }
                        catch (OverflowException) when (!checkOverflow) { converted = 0; }
                        return !IntegerTypes.IsNative(storage) || IntegerTypes.Fits(IntegerTypes.Value(converted, storage), IntegerTypes.ConstantType(storage))
                            ? new(converted, target!, location) : null;
                    }
                    var number = IntegerTypes.Value(source.Value, source.Type);
                    if (IntegerTypes.IsNative(storage))
                        return IntegerTypes.Fits(number, IntegerTypes.ConstantType(storage)) ? new((long)number, target!, location) : null;
                    return checkOverflow && !IntegerTypes.Fits(number, storage) ? null
                        : new(IntegerTypes.Truncate(number, storage), target!, location);
                }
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
                        if (!NumericTypes.IsNumeric(whenTrue.Type) || !NumericTypes.IsNumeric(whenFalse.Type)) return null;
                        if (NumericTypes.ConstantConversion(whenFalse, whenTrue.Type)) conditionalType = whenTrue.Type;
                        else if (NumericTypes.ConstantConversion(whenTrue, whenFalse.Type)) conditionalType = whenFalse.Type;
                        else return null;
                    }
                }
                var selected = condition.Value != 0 ? whenTrue : whenFalse;
                return new(NumericTypes.Convert(selected.Value, selected.Type, conditionalType), conditionalType, location);
            }
            if (syntax is PrefixUnaryExpressionSyntax unary)
            {
                if (unary.IsKind(SyntaxKind.UnaryMinusExpression) && unary.Operand is LiteralExpressionSyntax numberLiteral)
                {
                    if (numberLiteral.Token.Value is uint magnitude && magnitude == 2147483648 && IsIntMinimumLiteral(numberLiteral))
                        return new(int.MinValue, TypeSymbol.Int, location);
                    if (numberLiteral.Token.Value is ulong wideMagnitude && wideMagnitude == 9223372036854775808UL && IsLongMinimumLiteral(numberLiteral))
                        return new(long.MinValue, TypeSymbol.Long, location);
                }
                if (Evaluate(unary.Operand, checkOverflow) is not { } operand) return null;
                if (NumericTypes.IsFloating(operand.Type))
                    return unary.IsKind(SyntaxKind.UnaryPlusExpression) ? operand : unary.IsKind(SyntaxKind.UnaryMinusExpression)
                        ? new(NumericTypes.Negate(operand.Value, operand.Type), operand.Type, location) : null;
                if (operand.Type is EnumTypeSymbol enumOperand)
                    return unary.IsKind(SyntaxKind.BitwiseNotExpression)
                        ? new(IntegerTypes.Truncate(~operand.Value, enumOperand.UnderlyingType), enumOperand, location) : null;
                if (operand.Type == TypeSymbol.Bool)
                    return unary.IsKind(SyntaxKind.LogicalNotExpression) ? new(operand.Value == 0 ? 1 : 0, TypeSymbol.Bool, location) : null;
                if (!IsInteger(operand.Type) || (operand.Type == TypeSymbol.ULong || operand.Type == TypeSymbol.NUInt) && unary.IsKind(SyntaxKind.UnaryMinusExpression)) return null;
                if (IntegerTypes.IsNative(operand.Type) && unary.IsKind(SyntaxKind.BitwiseNotExpression)) return null;
                var type = IntegerTypes.IsNative(operand.Type) ? operand.Type : operand.Type == TypeSymbol.ULong ? TypeSymbol.ULong : operand.Type == TypeSymbol.Long || operand.Type == TypeSymbol.UInt && unary.IsKind(SyntaxKind.UnaryMinusExpression)
                    ? TypeSymbol.Long : operand.Type == TypeSymbol.UInt ? TypeSymbol.UInt : TypeSymbol.Int;
                long number = IntegerTypes.Truncate(IntegerTypes.Value(operand.Value, operand.Type), type);
                long? result = unary.Kind() switch
                {
                    SyntaxKind.UnaryPlusExpression => number,
                    SyntaxKind.UnaryMinusExpression => IntegerArithmetic.Evaluate(0, BinaryOperator.Subtract, number, type, checkOverflow),
                    SyntaxKind.BitwiseNotExpression => IntegerTypes.Truncate(~number, type),
                    _ => null
                };
                return result is { } value && (!IntegerTypes.IsNative(type) || IntegerTypes.Fits(IntegerTypes.Value(value, type), IntegerTypes.ConstantType(type))) ? new(value, type, location) : null;
            }
            if (syntax is not BinaryExpressionSyntax binary || Evaluate(binary.Left, checkOverflow) is not { } left ||
                Evaluate(binary.Right, checkOverflow) is not { } right) return null;
            if (left.Type is EnumTypeSymbol || right.Type is EnumTypeSymbol)
                return EnumConstant(left, binary.Kind(), right, checkOverflow, location);
            var op = Operator(binary.Kind());
            if (op is null) return null;
            if ((NumericTypes.IsFloating(left.Type) || NumericTypes.IsFloating(right.Type)) && NumericTypes.BinaryType(left.Type, right.Type) is { } floating)
            {
                if (op is not (BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply or BinaryOperator.Divide or BinaryOperator.Remainder or
                    BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual)) return null;
                return new(NumericTypes.Evaluate(NumericTypes.Convert(left.Value, left.Type, floating), op.Value,
                    NumericTypes.Convert(right.Value, right.Type, floating), floating), IsComparison(op.Value) ? TypeSymbol.Bool : floating, location);
            }
            var shift = op is BinaryOperator.ShiftLeft or BinaryOperator.ShiftRight or BinaryOperator.UnsignedShiftRight;
            TypeSymbol? numericType;
            if (left.Type == TypeSymbol.Bool && right.Type == TypeSymbol.Bool &&
                op is BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.BitAnd or BinaryOperator.BitOr or BinaryOperator.BitXor or BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr)
                numericType = TypeSymbol.Bool;
            else if (!IsInteger(left.Type) || !IsInteger(right.Type) || op is BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr)
                return null;
            else numericType = shift ? !IntegerTypes.Implicit(right.Type, TypeSymbol.Int) ? null
                : IntegerTypes.Is64(left.Type) ? left.Type : left.Type == TypeSymbol.UInt ? TypeSymbol.UInt : TypeSymbol.Int
                : IntegerTypes.BinaryType(left.Type, right.Type, left, right);
            if (numericType is null) return null;
            long a = IntegerTypes.Truncate(IntegerTypes.Value(left.Value, left.Type), numericType);
            long b = shift ? right.Value : IntegerTypes.Truncate(IntegerTypes.Value(right.Value, right.Type), numericType);
            var resultType = IsComparison(op.Value) ? TypeSymbol.Bool : numericType;
            if (IntegerTypes.IsNative(numericType))
            {
                // Native constants use the portable 32-bit domain. Left shifts
                // must also fit without truncation; complement is never constant.
                var portable = IntegerTypes.ConstantType(numericType);
                if (op == BinaryOperator.ShiftLeft)
                {
                    var shifted = IntegerTypes.Value(a, numericType) << ((int)b & 63);
                    return IntegerTypes.Fits(shifted, portable) ? new((long)shifted, resultType, location) : null;
                }
                if (op == BinaryOperator.UnsignedShiftRight && a < 0) return null;
                var value = IntegerArithmetic.Evaluate(a, op.Value, b, portable, true);
                return new((long)IntegerTypes.Value(value, portable), resultType, location);
            }
            return new(IntegerArithmetic.Evaluate(a, op.Value, b, numericType, checkOverflow), resultType, location);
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
        if (op != BinaryOperator.Add)
        {
            if (left.Type is EnumTypeSymbol leftEnum && EnumOperations.IsZero(right) &&
                (op != BinaryOperator.Subtract || right.Type != leftEnum.UnderlyingType))
                right = new(right.Value, left.Type, right.Location);
            if (right.Type is EnumTypeSymbol && EnumOperations.IsZero(left)) left = new(left.Value, right.Type, left.Location);
        }
        if (left.Type is EnumTypeSymbol first && IntegerTypes.ConstantConversion(right, first.UnderlyingType))
            right = new(IntegerTypes.Truncate(IntegerTypes.Value(right.Value, right.Type), first.UnderlyingType), first.UnderlyingType, right.Location);
        if (right.Type is EnumTypeSymbol second && IntegerTypes.ConstantConversion(left, second.UnderlyingType))
            left = new(IntegerTypes.Truncate(IntegerTypes.Value(left.Value, left.Type), second.UnderlyingType), second.UnderlyingType, left.Location);
        var type = EnumOperations.Result(left.Type, op.Value, right.Type);
        if (type is null) return null;
        var arithmeticType = IntegerTypes.Storage(left.Type) == TypeSymbol.ULong || IntegerTypes.Storage(right.Type) == TypeSymbol.ULong ? TypeSymbol.ULong : IntegerTypes.Storage(left.Type) == TypeSymbol.Long || IntegerTypes.Storage(right.Type) == TypeSymbol.Long ? TypeSymbol.Long
            : IntegerTypes.IsUInt(left.Type) || IntegerTypes.IsUInt(right.Type) ? TypeSymbol.UInt : TypeSymbol.Int;
        long x = IntegerTypes.Truncate(IntegerTypes.Value(left.Value, left.Type), arithmeticType);
        long y = IntegerTypes.Truncate(IntegerTypes.Value(right.Value, right.Type), arithmeticType);
        long value = IntegerArithmetic.Evaluate(x, op.Value, y, arithmeticType, checkOverflow);
        var storage = type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : type;
        if (IntegerTypes.IsNarrow(storage))
        {
            if (checkOverflow && !IntegerTypes.Fits(value, storage)) return null;
            value = IntegerTypes.Truncate(value, storage);
        }
        return new(value, type, location);
    }

    private static bool IsComparison(BinaryOperator op) => op is BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or
        BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual;

    private static BinaryOperator? Operator(SyntaxKind syntax) => syntax switch
    {
        SyntaxKind.AddExpression => BinaryOperator.Add, SyntaxKind.SubtractExpression => BinaryOperator.Subtract,
        SyntaxKind.MultiplyExpression => BinaryOperator.Multiply, SyntaxKind.DivideExpression => BinaryOperator.Divide,
        SyntaxKind.ModuloExpression => BinaryOperator.Remainder, SyntaxKind.LeftShiftExpression => BinaryOperator.ShiftLeft,
        SyntaxKind.RightShiftExpression => BinaryOperator.ShiftRight, SyntaxKind.UnsignedRightShiftExpression => BinaryOperator.UnsignedShiftRight,
        SyntaxKind.BitwiseAndExpression => BinaryOperator.BitAnd, SyntaxKind.BitwiseOrExpression => BinaryOperator.BitOr,
        SyntaxKind.ExclusiveOrExpression => BinaryOperator.BitXor, SyntaxKind.EqualsExpression => BinaryOperator.Equal,
        SyntaxKind.NotEqualsExpression => BinaryOperator.NotEqual, SyntaxKind.LessThanExpression => BinaryOperator.Less,
        SyntaxKind.LessThanOrEqualExpression => BinaryOperator.LessOrEqual, SyntaxKind.GreaterThanExpression => BinaryOperator.Greater,
        SyntaxKind.GreaterThanOrEqualExpression => BinaryOperator.GreaterOrEqual,
        SyntaxKind.LogicalAndExpression => BinaryOperator.LogicalAnd, SyntaxKind.LogicalOrExpression => BinaryOperator.LogicalOr,
        _ => null
    };

    private static bool IsInteger(TypeSymbol type) => IntegerTypes.IsInteger(type);
}
