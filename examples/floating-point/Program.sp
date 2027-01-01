using System;

static class Program
{
    static int Classify(double value) => value switch
    {
        double.NaN => 0,
        < 0 => 1,
        0 => 2,
        > 0 => 3
    };

    static int Main()
    {
        float[] samples = { 1.5f, 2.5f, 3.5f };
        ReadOnlySpan<float> input = samples;
        double total = 0;
        for (int i = 0; i < input.Length; i++) total += input[i];
        double average = total / input.Length;
        if (average != 2.5) return 1;

        float rounded = 16_777_216f;
        if (rounded + 1f != rounded) return 2;
        if (checked((int)average) != 2) return 3;

        double negativeZero = -0.0;
        if (!double.IsNegativeInfinity(1.0 / negativeZero)) return 4;
        double zero = 0;
        if (!double.IsNaN(zero / zero)) return 5;
        if (Classify(zero / zero) != 0 || Classify(negativeZero) != 2 || Classify(average) != 3) return 6;
        double? optional = average;
        if (optional is not (> 0 and double measured)) return 7;
        if (measured != average) return 8;
        return (-5.5 % 2.0) == -1.5 ? 0 : 9;
    }
}
