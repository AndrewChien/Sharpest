namespace Sharpest.Compiler;

// Values remain raw i32 bits throughout HIR/LIR; the type selects unsigned semantics.
internal static class UnsignedArithmetic
{
    public static int Evaluate(int left, BinaryOperator op, int right, bool checkOverflow)
    {
        uint a = unchecked((uint)left), b = unchecked((uint)right);
        var result = op switch
        {
            BinaryOperator.Add => checkOverflow ? checked(a + b) : unchecked(a + b),
            BinaryOperator.Subtract => checkOverflow ? checked(a - b) : unchecked(a - b),
            BinaryOperator.Multiply => checkOverflow ? checked(a * b) : unchecked(a * b),
            BinaryOperator.Divide => a / b, BinaryOperator.Remainder => a % b,
            BinaryOperator.ShiftLeft => a << right, BinaryOperator.ShiftRight or BinaryOperator.UnsignedShiftRight => a >> right,
            BinaryOperator.BitAnd => a & b, BinaryOperator.BitOr => a | b, BinaryOperator.BitXor => a ^ b,
            BinaryOperator.Equal => a == b ? 1u : 0u, BinaryOperator.NotEqual => a != b ? 1u : 0u,
            BinaryOperator.Less => a < b ? 1u : 0u, BinaryOperator.LessOrEqual => a <= b ? 1u : 0u,
            BinaryOperator.Greater => a > b ? 1u : 0u, BinaryOperator.GreaterOrEqual => a >= b ? 1u : 0u,
            _ => throw new InvalidOperationException("Unsupported uint operator.")
        };
        return unchecked((int)result);
    }
}
