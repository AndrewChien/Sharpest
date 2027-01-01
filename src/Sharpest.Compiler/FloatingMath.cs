namespace Sharpest.Compiler;

internal static class FloatingMath
{
    public static UnaryOperator? Operation(string name) => name switch
    {
        "Abs" => UnaryOperator.FloatAbs, "Sign" => UnaryOperator.FloatSign, "Sqrt" => UnaryOperator.FloatSqrt,
        "Floor" => UnaryOperator.FloatFloor, "Ceiling" => UnaryOperator.FloatCeiling,
        "Truncate" => UnaryOperator.FloatTruncate, "Round" => UnaryOperator.FloatRound,
        "BitIncrement" => UnaryOperator.FloatBitIncrement, "BitDecrement" => UnaryOperator.FloatBitDecrement, _ => null
    };

    public static bool IsOperation(UnaryOperator operation) => operation is UnaryOperator.FloatAbs or UnaryOperator.FloatSign or
        UnaryOperator.FloatSqrt or UnaryOperator.FloatFloor or UnaryOperator.FloatCeiling or UnaryOperator.FloatTruncate or UnaryOperator.FloatRound or
        UnaryOperator.FloatBitIncrement or UnaryOperator.FloatBitDecrement;

    public static int? RoundingMode(UnaryOperator operation) => operation switch
    {
        UnaryOperator.FloatFloor => 0, UnaryOperator.FloatCeiling => 1,
        UnaryOperator.FloatTruncate => 2, UnaryOperator.FloatRound => 3, _ => null
    };

    public static long Evaluate(UnaryOperator operation, long bits, TypeSymbol type)
    {
        if (operation is UnaryOperator.FloatBitIncrement or UnaryOperator.FloatBitDecrement)
        {
            var decrement = operation == UnaryOperator.FloatBitDecrement;
            if (type == TypeSymbol.Float)
            {
                var input = BitConverter.Int32BitsToSingle(unchecked((int)bits));
                return unchecked((uint)BitConverter.SingleToInt32Bits(decrement ? MathF.BitDecrement(input) : MathF.BitIncrement(input)));
            }
            var input64 = BitConverter.Int64BitsToDouble(bits);
            return BitConverter.DoubleToInt64Bits(decrement ? Math.BitDecrement(input64) : Math.BitIncrement(input64));
        }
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
