using System;

namespace Sharpest.Numerics.Native;

public static class Api
{
    public static double Scale(ReadOnlySpan<float> source, Span<double> destination,
        double gain, float offset, out int written)
    {
        written = 0;
        if (destination.Length < source.Length) return double.NaN;
        double sum = 0;
        for (int i = 0; i < source.Length; i++)
        {
            double value = source[i] * gain + offset;
            destination[i] = value;
            sum += value;
        }
        written = source.Length;
        return sum;
    }
}
