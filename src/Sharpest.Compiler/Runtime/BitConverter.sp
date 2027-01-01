namespace System
{
    public static class BitConverter
    {
        // The compiler supplies bit-preserving bodies for these embedded declarations.
        public static int SingleToInt32Bits(float value) => default;
        public static uint SingleToUInt32Bits(float value) => default;
        public static float Int32BitsToSingle(int value) => default;
        public static float UInt32BitsToSingle(uint value) => default;
        public static long DoubleToInt64Bits(double value) => default;
        public static ulong DoubleToUInt64Bits(double value) => default;
        public static double Int64BitsToDouble(long value) => default;
        public static double UInt64BitsToDouble(ulong value) => default;
    }
}
