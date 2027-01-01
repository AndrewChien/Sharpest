namespace System.Numerics
{
    public static class BitOperations
    {
        // The compiler supplies intrinsic bodies for counts and rotations in this embedded resource.
        public static int PopCount(uint value) => default;
        public static int PopCount(ulong value) => default;
        public static int PopCount(nuint value) => default;
        public static int LeadingZeroCount(uint value) => default;
        public static int LeadingZeroCount(ulong value) => default;
        public static int LeadingZeroCount(nuint value) => default;
        public static int TrailingZeroCount(int value) => default;
        public static int TrailingZeroCount(uint value) => default;
        public static int TrailingZeroCount(long value) => default;
        public static int TrailingZeroCount(ulong value) => default;
        public static int TrailingZeroCount(nint value) => default;
        public static int TrailingZeroCount(nuint value) => default;
        public static uint RotateLeft(uint value, int offset) => default;
        public static ulong RotateLeft(ulong value, int offset) => default;
        public static nuint RotateLeft(nuint value, int offset) => default;
        public static uint RotateRight(uint value, int offset) => default;
        public static ulong RotateRight(ulong value, int offset) => default;
        public static nuint RotateRight(nuint value, int offset) => default;

        public static bool IsPow2(int value) => value > 0 && (value & (value - 1)) == 0;
        public static bool IsPow2(uint value) => value != 0 && (value & (value - 1)) == 0;
        public static bool IsPow2(long value) => value > 0 && (value & (value - 1)) == 0;
        public static bool IsPow2(ulong value) => value != 0 && (value & (value - 1)) == 0;
        public static bool IsPow2(nint value) => value > 0 && (value & (value - 1)) == 0;
        public static bool IsPow2(nuint value) => value != 0 && (value & (value - 1)) == 0;
        public static int Log2(uint value) => value == 0 ? 0 : 31 - LeadingZeroCount(value);
        public static int Log2(ulong value) => value == 0 ? 0 : 63 - LeadingZeroCount(value);
        public static int Log2(nuint value) => value == 0 ? 0 : nuint.Size * 8 - 1 - LeadingZeroCount(value);

        public static uint RoundUpToPowerOf2(uint value)
        {
            if (value == 0 || value > 0x80000000u) return 0;
            return 1u << (32 - LeadingZeroCount(value - 1));
        }
        public static ulong RoundUpToPowerOf2(ulong value)
        {
            if (value == 0 || value > 0x8000000000000000UL) return 0;
            return 1UL << (64 - LeadingZeroCount(value - 1));
        }
        public static nuint RoundUpToPowerOf2(nuint value)
        {
            if (value == 0 || value > ((nuint)1 << (nuint.Size * 8 - 1))) return 0;
            return (nuint)1 << (nuint.Size * 8 - LeadingZeroCount(value - 1));
        }
    }
}
