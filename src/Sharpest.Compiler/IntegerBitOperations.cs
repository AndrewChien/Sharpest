using System.Numerics;

namespace Sharpest.Compiler;

internal static class IntegerBitOperations
{
    public static UnaryOperator? CountOperation(string name) => name switch
    {
        "PopCount" => UnaryOperator.PopCount, "LeadingZeroCount" => UnaryOperator.LeadingZeroCount,
        "TrailingZeroCount" => UnaryOperator.TrailingZeroCount, _ => null
    };

    public static string? CountIntrinsic(UnaryOperator operation) => operation switch
    {
        UnaryOperator.PopCount => "ctpop", UnaryOperator.LeadingZeroCount => "ctlz",
        UnaryOperator.TrailingZeroCount => "cttz", _ => null
    };

    public static string? RotateIntrinsic(BinaryOperator operation) => operation switch
    {
        BinaryOperator.RotateLeft => "fshl", BinaryOperator.RotateRight => "fshr", _ => null
    };

    public static long Count(UnaryOperator operation, long bits, TypeSymbol type) => IntegerTypes.Is64(type)
        ? operation switch
        {
            UnaryOperator.PopCount => BitOperations.PopCount(unchecked((ulong)bits)),
            UnaryOperator.LeadingZeroCount => BitOperations.LeadingZeroCount(unchecked((ulong)bits)),
            UnaryOperator.TrailingZeroCount => BitOperations.TrailingZeroCount(unchecked((ulong)bits)),
            _ => throw new InvalidOperationException("Unsupported bit count.")
        }
        : operation switch
        {
            UnaryOperator.PopCount => BitOperations.PopCount(unchecked((uint)bits)),
            UnaryOperator.LeadingZeroCount => BitOperations.LeadingZeroCount(unchecked((uint)bits)),
            UnaryOperator.TrailingZeroCount => BitOperations.TrailingZeroCount(unchecked((uint)bits)),
            _ => throw new InvalidOperationException("Unsupported bit count.")
        };

    public static long Rotate(BinaryOperator operation, long bits, long offset, TypeSymbol type)
    {
        var amount = unchecked((int)offset);
        if (IntegerTypes.Is64(type))
            return unchecked((long)(operation == BinaryOperator.RotateLeft
                ? BitOperations.RotateLeft(unchecked((ulong)bits), amount)
                : BitOperations.RotateRight(unchecked((ulong)bits), amount)));
        return unchecked((int)(operation == BinaryOperator.RotateLeft
            ? BitOperations.RotateLeft(unchecked((uint)bits), amount)
            : BitOperations.RotateRight(unchecked((uint)bits), amount)));
    }
}
