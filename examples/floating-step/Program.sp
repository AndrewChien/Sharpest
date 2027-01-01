using System;

static class Program
{
    static int Main()
    {
        float below = MathF.BitDecrement(1f);
        float above = MathF.BitIncrement(1f);
        if (!(below < 1f && above > 1f)) return 1;
        if (float.BitIncrement(below) != 1f || float.BitDecrement(above) != 1f) return 2;

        // Moving from the smallest subnormal to zero preserves its sign.
        double negativeZero = double.BitIncrement(-double.Epsilon);
        double positiveZero = double.BitDecrement(double.Epsilon);
        if (negativeZero != 0 || !double.IsNegative(negativeZero)) return 3;
        if (positiveZero != 0 || double.IsNegative(positiveZero)) return 4;
        if (Math.BitIncrement(-0.0) != double.Epsilon) return 5;
        if (Math.BitDecrement(0.0) != -double.Epsilon) return 6;

        if (Math.BitDecrement(double.PositiveInfinity) != double.MaxValue) return 7;
        if (Math.BitIncrement(double.NegativeInfinity) != double.MinValue) return 8;
        if (Math.BitIncrement(double.MaxValue) != double.PositiveInfinity) return 9;
        if (Math.BitDecrement(double.NegativeInfinity) != double.NegativeInfinity) return 10;

        // These calls are evaluated during initialization, rather than encoded as a static view.
        ReadOnlySpan<double> neighbors = [Math.BitDecrement(1d), Math.BitIncrement(1d)];
        Func<double, double> next = Math.BitIncrement;
        return neighbors[0] < 1 && neighbors[1] > 1 && next(0) == double.Epsilon ? 0 : 11;
    }
}
