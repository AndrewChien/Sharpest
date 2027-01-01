using System;
using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        ReadOnlySpan<double> left = [double.NaN, -0.0, 2.5];
        ReadOnlySpan<double> right = [-double.NaN, 0.0, 2.5];
        if (!left.SequenceEqual(right)) return 1;
        if (left.IndexOf(double.NaN) != 0) return 2;
        if (left.IndexOfAny(0, 2.5) != 1) return 3;

        List<float> samples = new(8) { 1, -float.NaN, -0f, float.NaN };
        if (!samples.Contains(float.NaN) || samples.IndexOf(0) != 2) return 4;
        if (!samples.Remove(float.NaN) || samples.IndexOf(float.NaN) != 2) return 5;
        if (!samples.Remove(0) || samples.Count != 2 || samples.Capacity != 8) return 6;
        return samples[0] == 1 && float.IsNaN(samples[1]) ? 0 : 7;
    }
}
