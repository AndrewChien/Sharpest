namespace Sharpest.Compiler;

internal static class EnumOperations
{
    public static bool IsZero(HirConstant? value) => value is { Value: 0 } && (IntegerTypes.IsInteger(value.Type) && value.Type != TypeSymbol.Char);

    public static TypeSymbol? Result(TypeSymbol left, BinaryOperator op, TypeSymbol right)
    {
        if (left is EnumTypeSymbol first)
        {
            if (right == first.UnderlyingType && op is BinaryOperator.Add or BinaryOperator.Subtract) return first;
            if (right == first)
                return op switch
                {
                    BinaryOperator.Subtract => first.UnderlyingType,
                    BinaryOperator.BitAnd or BinaryOperator.BitOr or BinaryOperator.BitXor => first,
                    BinaryOperator.Equal or BinaryOperator.NotEqual or BinaryOperator.Less or BinaryOperator.LessOrEqual or
                        BinaryOperator.Greater or BinaryOperator.GreaterOrEqual => TypeSymbol.Bool,
                    _ => null
                };
        }
        if (right is EnumTypeSymbol second && left == second.UnderlyingType && op is BinaryOperator.Add or BinaryOperator.Subtract) return second;
        return null;
    }
}
