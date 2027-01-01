namespace Sharpest.Compiler;

internal static class FloatingPatterns
{
    private static long Infinity(TypeSymbol type) => type == TypeSymbol.Float ? 0x7f800000L : 0x7ff0000000000000L;

    // Compile-time pattern coordinates only: ordered IEEE values, merged signed
    // zeros, then one NaN class. Generated programs compare floating scalars.
    public static ScalarPatternRange Domain(TypeSymbol type) => new(0, (Int128)Infinity(type) * 2 + 1);

    public static Int128 Key(long bits, TypeSymbol type)
    {
        var sign = type == TypeSymbol.Float ? 0x80000000L : long.MinValue;
        var magnitude = bits & ~sign;
        var infinity = Infinity(type);
        if (magnitude > infinity) return Domain(type).Max;
        return (bits & sign) != 0 ? (Int128)infinity - magnitude : (Int128)infinity + magnitude;
    }

    public static long Bits(Int128 key, TypeSymbol type)
    {
        var infinity = Infinity(type);
        return key < infinity ? (long)(infinity - key) | (type == TypeSymbol.Float ? 0x80000000L : long.MinValue)
            : key == Domain(type).Max ? NumericTypes.Encode(double.NaN, type) : (long)(key - infinity);
    }
}
