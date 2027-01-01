namespace Sharpest.Compiler;

internal static class IntegerArithmetic
{
    // i32 values retain their signed bit representation; uint is interpreted by its type.
    public static long Evaluate(long left, BinaryOperator op, long right, TypeSymbol type, bool checkOverflow)
    {
        type = IntegerTypes.Storage(type);
        if (type == TypeSymbol.UInt) return UnsignedArithmetic.Evaluate((int)left, op, (int)right, checkOverflow);
        if (type != TypeSymbol.Long)
        {
            int a = (int)left, b = (int)right;
            return op switch
            {
                BinaryOperator.Add => checkOverflow ? checked(a + b) : unchecked(a + b),
                BinaryOperator.Subtract => checkOverflow ? checked(a - b) : unchecked(a - b),
                BinaryOperator.Multiply => checkOverflow ? checked(a * b) : unchecked(a * b),
                BinaryOperator.Divide => a / b,
                BinaryOperator.Remainder => a == int.MinValue && b == -1 ? 0 : a % b,
                BinaryOperator.ShiftLeft => a << b, BinaryOperator.ShiftRight => a >> b,
                BinaryOperator.UnsignedShiftRight => a >>> b,
                _ => Common(a, op, b)
            };
        }
        return op switch
        {
            BinaryOperator.Add => checkOverflow ? checked(left + right) : unchecked(left + right),
            BinaryOperator.Subtract => checkOverflow ? checked(left - right) : unchecked(left - right),
            BinaryOperator.Multiply => checkOverflow ? checked(left * right) : unchecked(left * right),
            BinaryOperator.Divide => left / right,
            BinaryOperator.Remainder => left == long.MinValue && right == -1 ? 0 : left % right,
            BinaryOperator.ShiftLeft => left << (int)right, BinaryOperator.ShiftRight => left >> (int)right,
            BinaryOperator.UnsignedShiftRight => left >>> (int)right,
            _ => Common(left, op, right)
        };
    }

    private static long Common(long left, BinaryOperator op, long right) => op switch
    {
        BinaryOperator.BitAnd or BinaryOperator.LogicalAnd => left & right,
        BinaryOperator.BitOr or BinaryOperator.LogicalOr => left | right, BinaryOperator.BitXor => left ^ right,
        BinaryOperator.Equal => left == right ? 1 : 0, BinaryOperator.NotEqual => left != right ? 1 : 0,
        BinaryOperator.Less => left < right ? 1 : 0, BinaryOperator.LessOrEqual => left <= right ? 1 : 0,
        BinaryOperator.Greater => left > right ? 1 : 0, BinaryOperator.GreaterOrEqual => left >= right ? 1 : 0,
        _ => throw new InvalidOperationException("Unsupported integer operator.")
    };
}
