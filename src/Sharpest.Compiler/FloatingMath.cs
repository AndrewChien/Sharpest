namespace Sharpest.Compiler;

internal static class FloatingMath
{
    public static UnaryOperator? Operation(string name) => name switch
    {
        "Abs" => UnaryOperator.FloatAbs, "Sign" => UnaryOperator.FloatSign, "Sqrt" => UnaryOperator.FloatSqrt,
        "Floor" => UnaryOperator.FloatFloor, "Ceiling" => UnaryOperator.FloatCeiling,
        "Truncate" => UnaryOperator.FloatTruncate, "Round" => UnaryOperator.FloatRound, _ => null
    };

    public static bool IsOperation(UnaryOperator operation) => operation is UnaryOperator.FloatAbs or UnaryOperator.FloatSign or
        UnaryOperator.FloatSqrt or UnaryOperator.FloatFloor or UnaryOperator.FloatCeiling or UnaryOperator.FloatTruncate or UnaryOperator.FloatRound;

    public static int? RoundingMode(UnaryOperator operation) => operation switch
    {
        UnaryOperator.FloatFloor => 0, UnaryOperator.FloatCeiling => 1,
        UnaryOperator.FloatTruncate => 2, UnaryOperator.FloatRound => 3, _ => null
    };

    public static long Evaluate(UnaryOperator operation, long bits, TypeSymbol type)
    {
        var value = NumericTypes.Decode(bits, type);
        if (operation == UnaryOperator.FloatSign)
        {
            if (double.IsNaN(value)) throw new SharpestPanicException("NaN 没有可用的数值符号。");
            return Math.Sign(value);
        }
        if (type == TypeSymbol.Float)
        {
            var number = (float)value;
            return NumericTypes.Encode(operation switch
            {
                UnaryOperator.FloatAbs => MathF.Abs(number), UnaryOperator.FloatSqrt => MathF.Sqrt(number),
                UnaryOperator.FloatFloor => MathF.Floor(number), UnaryOperator.FloatCeiling => MathF.Ceiling(number),
                UnaryOperator.FloatTruncate => MathF.Truncate(number), UnaryOperator.FloatRound => MathF.Round(number),
                _ => throw new InvalidOperationException("Unsupported floating math operation.")
            }, type);
        }
        return NumericTypes.Encode(operation switch
        {
            UnaryOperator.FloatAbs => Math.Abs(value), UnaryOperator.FloatSqrt => Math.Sqrt(value),
            UnaryOperator.FloatFloor => Math.Floor(value), UnaryOperator.FloatCeiling => Math.Ceiling(value),
            UnaryOperator.FloatTruncate => Math.Truncate(value), UnaryOperator.FloatRound => Math.Round(value),
            _ => throw new InvalidOperationException("Unsupported floating math operation.")
        }, type);
    }
}
