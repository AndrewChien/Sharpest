namespace System
{
    public static class MathF
    {
        public static float Min(float x, float y) => x != y
            ? x < y || float.IsNaN(x) ? x : y : float.IsNegative(x) ? x : y;
        public static float Max(float x, float y) => x != y
            ? x > y || float.IsNaN(x) ? x : y : float.IsNegative(x) ? y : x;
        public static float Abs(float x) => float.Abs(x);
        public static int Sign(float x) => float.Sign(x);
        public static float BitIncrement(float x) => float.BitIncrement(x);
        public static float BitDecrement(float x) => float.BitDecrement(x);
        public static float Sqrt(float x) => float.Sqrt(x);
        public static float Floor(float x) => float.Floor(x);
        public static float Ceiling(float x) => float.Ceiling(x);
        public static float Truncate(float x) => float.Truncate(x);
        public static float Round(float x) => float.Round(x);
    }
}
