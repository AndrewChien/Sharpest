using System;

static class Program
{
    static int Main()
    {
        int count = Math.Clamp(12, 0, 7);
        float gain = float.Clamp(-2f, 0f, 1f);
        nuint size = Math.Clamp(nuint.MaxValue, (nuint)0, nuint.MaxValue);
        if (count != 7 || gain != 0 || size != nuint.MaxValue) return 1;

        double zero = Math.Clamp(-0.0, 0.0, 0.0);
        if (!double.IsNegative(zero)) return 2;
        if (!double.IsNaN(Math.Clamp(double.NaN, 0, 1))) return 3;
        if (Math.Clamp(5f, float.NaN, 3f) != 3) return 4;

        Func<int, int, int, int> clamp = Math.Clamp;
        return clamp(7, 3, 9) == 7 ? 0 : 5;
    }
}
