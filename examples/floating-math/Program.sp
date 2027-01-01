using System;

static class Program
{
    static int Main()
    {
        // MathF preserves float precision; Math.Sqrt returns double.
        float distance = MathF.Sqrt(3f * 3f + 4f * 4f);
        if (distance != 5 || Math.Sqrt(81) != 9) return 1;

        if (Math.Round(2.5) != 2 || Math.Round(3.5) != 4) return 2;
        if (MathF.Floor(-2.75f) != -3 || MathF.Ceiling(-2.75f) != -2) return 3;
        if (Math.Truncate(-2.75) != -2 || Math.Sign(-2.75) != -1) return 4;

        double negativeZero = -0.0;
        if (!double.IsNegative(Math.Min(0.0, negativeZero))) return 5;
        if (double.IsNegative(Math.Max(negativeZero, 0.0))) return 6;
        if (double.IsNegative(Math.Abs(negativeZero))) return 7;
        if (!double.IsNegative(Math.Round(-0.5))) return 8;
        if (!double.IsNaN(Math.Max(1, double.NaN))) return 9;

        Func<float, float> round = MathF.Round;
        return round(2.5f) == 2 ? 0 : 10;
    }
}
