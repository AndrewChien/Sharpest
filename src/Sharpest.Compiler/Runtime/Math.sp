namespace System
{
    public static class Math
    {
        public static byte Clamp(byte value, byte min, byte max) => byte.Clamp(value, min, max);
        public static sbyte Clamp(sbyte value, sbyte min, sbyte max) => sbyte.Clamp(value, min, max);
        public static short Clamp(short value, short min, short max) => short.Clamp(value, min, max);
        public static ushort Clamp(ushort value, ushort min, ushort max) => ushort.Clamp(value, min, max);
        public static int Clamp(int value, int min, int max) => int.Clamp(value, min, max);
        public static uint Clamp(uint value, uint min, uint max) => uint.Clamp(value, min, max);
        public static long Clamp(long value, long min, long max) => long.Clamp(value, min, max);
        public static ulong Clamp(ulong value, ulong min, ulong max) => ulong.Clamp(value, min, max);
        public static nint Clamp(nint value, nint min, nint max) => nint.Clamp(value, min, max);
        public static nuint Clamp(nuint value, nuint min, nuint max) => nuint.Clamp(value, min, max);
        public static float Clamp(float value, float min, float max) => float.Clamp(value, min, max);
        public static double Clamp(double value, double min, double max) => double.Clamp(value, min, max);

        public static float Min(float val1, float val2) => val1 != val2
            ? val1 < val2 || float.IsNaN(val1) ? val1 : val2 : float.IsNegative(val1) ? val1 : val2;
        public static double Min(double val1, double val2) => val1 != val2
            ? val1 < val2 || double.IsNaN(val1) ? val1 : val2 : double.IsNegative(val1) ? val1 : val2;
        public static float Max(float val1, float val2) => val1 != val2
            ? val1 > val2 || float.IsNaN(val1) ? val1 : val2 : float.IsNegative(val1) ? val2 : val1;
        public static double Max(double val1, double val2) => val1 != val2
            ? val1 > val2 || double.IsNaN(val1) ? val1 : val2 : double.IsNegative(val1) ? val2 : val1;
        public static float Abs(float value) => float.Abs(value);
        public static double Abs(double value) => double.Abs(value);
        public static int Sign(float value) => float.Sign(value);
        public static int Sign(double value) => double.Sign(value);
        public static double BitIncrement(double x) => double.BitIncrement(x);
        public static double BitDecrement(double x) => double.BitDecrement(x);
        public static double Sqrt(double d) => double.Sqrt(d);
        public static double Floor(double d) => double.Floor(d);
        public static double Ceiling(double a) => double.Ceiling(a);
        public static double Truncate(double d) => double.Truncate(d);
        public static double Round(double a) => double.Round(a);

        public static byte Min(byte val1, byte val2) => val1 < val2 ? val1 : val2;
        public static sbyte Min(sbyte val1, sbyte val2) => val1 < val2 ? val1 : val2;
        public static short Min(short val1, short val2) => val1 < val2 ? val1 : val2;
        public static ushort Min(ushort val1, ushort val2) => val1 < val2 ? val1 : val2;
        public static int Min(int val1, int val2) => val1 < val2 ? val1 : val2;
        public static uint Min(uint val1, uint val2) => val1 < val2 ? val1 : val2;
        public static long Min(long val1, long val2) => val1 < val2 ? val1 : val2;
        public static ulong Min(ulong val1, ulong val2) => val1 < val2 ? val1 : val2;

        public static byte Max(byte val1, byte val2) => val1 > val2 ? val1 : val2;
        public static sbyte Max(sbyte val1, sbyte val2) => val1 > val2 ? val1 : val2;
        public static short Max(short val1, short val2) => val1 > val2 ? val1 : val2;
        public static ushort Max(ushort val1, ushort val2) => val1 > val2 ? val1 : val2;
        public static int Max(int val1, int val2) => val1 > val2 ? val1 : val2;
        public static uint Max(uint val1, uint val2) => val1 > val2 ? val1 : val2;
        public static long Max(long val1, long val2) => val1 > val2 ? val1 : val2;
        public static ulong Max(ulong val1, ulong val2) => val1 > val2 ? val1 : val2;

        public static (byte Quotient, byte Remainder) DivRem(byte left, byte right)
        {
            int quotient = left / right;
            return ((byte)quotient, (byte)(left - quotient * right));
        }

        public static (sbyte Quotient, sbyte Remainder) DivRem(sbyte left, sbyte right)
        {
            int quotient = left / right;
            return (unchecked((sbyte)quotient), (sbyte)(left - quotient * right));
        }

        public static (short Quotient, short Remainder) DivRem(short left, short right)
        {
            int quotient = left / right;
            return (unchecked((short)quotient), (short)(left - quotient * right));
        }

        public static (ushort Quotient, ushort Remainder) DivRem(ushort left, ushort right)
        {
            int quotient = left / right;
            return ((ushort)quotient, (ushort)(left - quotient * right));
        }

        public static (int Quotient, int Remainder) DivRem(int left, int right)
        {
            int quotient = left / right;
            return (quotient, left - quotient * right);
        }

        public static (uint Quotient, uint Remainder) DivRem(uint left, uint right)
        {
            uint quotient = left / right;
            return (quotient, left - quotient * right);
        }

        public static (long Quotient, long Remainder) DivRem(long left, long right)
        {
            long quotient = left / right;
            return (quotient, unchecked(left - quotient * right));
        }

        public static (ulong Quotient, ulong Remainder) DivRem(ulong left, ulong right)
        {
            ulong quotient = left / right;
            return (quotient, unchecked(left - quotient * right));
        }

        public static long DivRem(long a, long b, out long result)
        {
            long quotient = a / b;
            result = unchecked(a - quotient * b);
            return quotient;
        }

        public static int DivRem(int a, int b, out int result)
        {
            int quotient = a / b;
            result = a - quotient * b;
            return quotient;
        }

        public static sbyte Abs(sbyte value) => value < 0 ? checked((sbyte)-value) : value;
        public static short Abs(short value) => value < 0 ? checked((short)-value) : value;
        public static int Abs(int value) => value < 0 ? checked(-value) : value;
        public static long Abs(long value) => value < 0 ? checked(-value) : value;

        public static int Sign(sbyte value) => value < 0 ? -1 : value > 0 ? 1 : 0;
        public static int Sign(short value) => value < 0 ? -1 : value > 0 ? 1 : 0;
        public static int Sign(int value) => value < 0 ? -1 : value > 0 ? 1 : 0;
        public static int Sign(long value) => value < 0 ? -1 : value > 0 ? 1 : 0;
    }
}
