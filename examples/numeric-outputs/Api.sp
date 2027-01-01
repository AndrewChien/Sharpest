using System;

namespace Sharpest.Numerics.Native;

public static class Api
{
    public static long Divide(long dividend, long divisor, out long remainder) => Math.DivRem(dividend, divisor, out remainder);

    public static int Bounds(ReadOnlySpan<double> values, out double min, out double max)
    {
        min = double.NaN;
        max = double.NaN;
        if (values.Length == 0) return 0;
        min = values[0];
        max = min;
        for (int i = 1; i < values.Length; i++)
        {
            min = Math.Min(min, values[i]);
            max = Math.Max(max, values[i]);
        }
        return 1;
    }
}
