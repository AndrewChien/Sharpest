namespace Sharpest.Numerics.Native;

public static class Api
{
    public static double Scale(long value, float gain, double offset) => value * (double)gain + offset;
    public static ulong Combine(ulong high, uint low) => high ^ low;
    public static char EchoCodeUnit(char value) => value;
}
