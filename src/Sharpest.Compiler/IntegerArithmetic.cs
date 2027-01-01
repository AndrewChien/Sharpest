namespace Sharpest.Compiler;

internal static class IntegerArithmetic
{
    // i32 values retain their signed bit representation; uint is interpreted by its type.
    public static long Evaluate(long left, BinaryOperator op, long right, TypeSymbol type, bool checkOverflow)
    {
        type = IntegerTypes.Storage(type);
        if (op is BinaryOperator.RotateLeft or BinaryOperator.RotateRight) return IntegerBitOperations.Rotate(op, left, right, type);
        if (type == TypeSymbol.UInt) return UnsignedArithmetic.Evaluate((int)left, op, (int)right, checkOverflow);
        if (type == TypeSymbol.ULong || type == TypeSymbol.NUInt) return EvaluateUnsigned64(left, op, right, checkOverflow);
        if (type != TypeSymbol.Long && type != TypeSymbol.NInt)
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

    private static long EvaluateUnsigned64(long left, BinaryOperator op, long right, bool checkOverflow)
    {
        ulong a = unchecked((ulong)left), b = unchecked((ulong)right);
        var result = op switch
        {
            BinaryOperator.Add => checkOverflow ? checked(a + b) : unchecked(a + b),
            BinaryOperator.Subtract => checkOverflow ? checked(a - b) : unchecked(a - b),
            BinaryOperator.Multiply => checkOverflow ? checked(a * b) : unchecked(a * b),
            BinaryOperator.Divide => a / b, BinaryOperator.Remainder => a % b,
            BinaryOperator.ShiftLeft => a << (int)right,
            BinaryOperator.ShiftRight or BinaryOperator.UnsignedShiftRight => a >> (int)right,
            BinaryOperator.BitAnd => a & b, BinaryOperator.BitOr => a | b, BinaryOperator.BitXor => a ^ b,
            BinaryOperator.Equal => a == b ? 1UL : 0UL, BinaryOperator.NotEqual => a != b ? 1UL : 0UL,
            BinaryOperator.Less => a < b ? 1UL : 0UL, BinaryOperator.LessOrEqual => a <= b ? 1UL : 0UL,
            BinaryOperator.Greater => a > b ? 1UL : 0UL, BinaryOperator.GreaterOrEqual => a >= b ? 1UL : 0UL,
            _ => throw new InvalidOperationException("Unsupported ulong operator.")
        };
        return unchecked((long)result);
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
