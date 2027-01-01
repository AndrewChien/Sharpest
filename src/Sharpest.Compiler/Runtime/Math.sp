namespace System
{
    public static class Math
    {
        public static byte Min(byte val1, byte val2) => val1 < val2 ? val1 : val2;
        public static sbyte Min(sbyte val1, sbyte val2) => val1 < val2 ? val1 : val2;
        public static short Min(short val1, short val2) => val1 < val2 ? val1 : val2;
        public static ushort Min(ushort val1, ushort val2) => val1 < val2 ? val1 : val2;
        public static int Min(int val1, int val2) => val1 < val2 ? val1 : val2;

        public static byte Max(byte val1, byte val2) => val1 > val2 ? val1 : val2;
        public static sbyte Max(sbyte val1, sbyte val2) => val1 > val2 ? val1 : val2;
        public static short Max(short val1, short val2) => val1 > val2 ? val1 : val2;
        public static ushort Max(ushort val1, ushort val2) => val1 > val2 ? val1 : val2;
        public static int Max(int val1, int val2) => val1 > val2 ? val1 : val2;

        public static sbyte Abs(sbyte value) => value < 0 ? checked((sbyte)-value) : value;
        public static short Abs(short value) => value < 0 ? checked((short)-value) : value;
        public static int Abs(int value) => value < 0 ? checked(-value) : value;

        public static int Sign(sbyte value) => value < 0 ? -1 : value > 0 ? 1 : 0;
        public static int Sign(short value) => value < 0 ? -1 : value > 0 ? 1 : 0;
        public static int Sign(int value) => value < 0 ? -1 : value > 0 ? 1 : 0;
    }
}
