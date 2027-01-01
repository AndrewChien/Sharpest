using System;

static class Program
{
    static int Main()
    {
        // Bit conversion preserves the representation instead of converting the numeric value.
        if (BitConverter.SingleToUInt32Bits(1f) != 0x3f800000u) return 1;
        if (BitConverter.Int32BitsToSingle(0x3f800000) != 1f) return 2;
        if (BitConverter.DoubleToUInt64Bits(1d) != 0x3ff0000000000000UL) return 3;
        if (BitConverter.Int64BitsToDouble(0x3ff0000000000000L) != 1d) return 4;

        float negativeZero = BitConverter.UInt32BitsToSingle(0x80000000u);
        if (negativeZero != 0f || BitConverter.SingleToInt32Bits(negativeZero) != int.MinValue) return 5;
        double negativeZero64 = BitConverter.UInt64BitsToDouble(0x8000000000000000UL);
        if (negativeZero64 != 0d || BitConverter.DoubleToInt64Bits(negativeZero64) != long.MinValue) return 6;

        // The NaN sign, payload and signaling bit survive the conversion and adjacent-value query.
        const uint nanBits = 0xff800123u;
        float nan = BitConverter.UInt32BitsToSingle(nanBits);
        if (!float.IsNaN(nan) || BitConverter.SingleToUInt32Bits(nan) != nanBits) return 7;
        if (BitConverter.SingleToUInt32Bits(MathF.BitIncrement(nan)) != nanBits) return 8;

        ReadOnlySpan<float> values = [BitConverter.Int32BitsToSingle(1), negativeZero];
        if (values[0] != float.Epsilon || BitConverter.SingleToInt32Bits(values[1]) != int.MinValue) return 9;
        Func<float, uint> encode = BitConverter.SingleToUInt32Bits;
        return encode(MathF.BitIncrement(1f)) == 0x3f800001u ? 0 : 10;
    }
}
