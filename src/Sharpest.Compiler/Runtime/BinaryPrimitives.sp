namespace System.Buffers.Binary
{
    public static class BinaryPrimitives
    {
        public static short ReadInt16LittleEndian(ReadOnlySpan<byte> source) => unchecked((short)ReadUInt16LittleEndian(source));

        public static void WriteInt16LittleEndian(Span<byte> destination, short value) => WriteUInt16LittleEndian(destination, unchecked((ushort)value));

        public static bool TryReadInt16LittleEndian(ReadOnlySpan<byte> source, out short value)
        {
            if (source.Length < 2)
            {
                value = default;
                return false;
            }
            value = ReadInt16LittleEndian(source);
            return true;
        }

        public static bool TryWriteInt16LittleEndian(Span<byte> destination, short value)
        {
            if (destination.Length < 2) return false;
            WriteInt16LittleEndian(destination, value);
            return true;
        }

        public static ushort ReadUInt16LittleEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 2);
            return unchecked((ushort)((uint)bytes[0] | ((uint)bytes[1] << 8)));
        }

        public static void WriteUInt16LittleEndian(Span<byte> destination, ushort value)
        {
            Span<byte> bytes = destination.Slice(0, 2);
            bytes[0] = unchecked((byte)value);
            bytes[1] = unchecked((byte)(value >> 8));
        }

        public static bool TryReadUInt16LittleEndian(ReadOnlySpan<byte> source, out ushort value)
        {
            if (source.Length < 2)
            {
                value = default;
                return false;
            }
            value = ReadUInt16LittleEndian(source);
            return true;
        }

        public static bool TryWriteUInt16LittleEndian(Span<byte> destination, ushort value)
        {
            if (destination.Length < 2) return false;
            WriteUInt16LittleEndian(destination, value);
            return true;
        }

        public static int ReadInt32LittleEndian(ReadOnlySpan<byte> source) => unchecked((int)ReadUInt32LittleEndian(source));

        public static void WriteInt32LittleEndian(Span<byte> destination, int value) => WriteUInt32LittleEndian(destination, unchecked((uint)value));

        public static bool TryReadInt32LittleEndian(ReadOnlySpan<byte> source, out int value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadInt32LittleEndian(source);
            return true;
        }

        public static bool TryWriteInt32LittleEndian(Span<byte> destination, int value)
        {
            if (destination.Length < 4) return false;
            WriteInt32LittleEndian(destination, value);
            return true;
        }

        public static uint ReadUInt32LittleEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 4);
            return (uint)bytes[0] | ((uint)bytes[1] << 8) | ((uint)bytes[2] << 16) | ((uint)bytes[3] << 24);
        }

        public static void WriteUInt32LittleEndian(Span<byte> destination, uint value)
        {
            Span<byte> bytes = destination.Slice(0, 4);
            bytes[0] = unchecked((byte)value);
            bytes[1] = unchecked((byte)(value >> 8));
            bytes[2] = unchecked((byte)(value >> 16));
            bytes[3] = unchecked((byte)(value >> 24));
        }

        public static bool TryReadUInt32LittleEndian(ReadOnlySpan<byte> source, out uint value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadUInt32LittleEndian(source);
            return true;
        }

        public static bool TryWriteUInt32LittleEndian(Span<byte> destination, uint value)
        {
            if (destination.Length < 4) return false;
            WriteUInt32LittleEndian(destination, value);
            return true;
        }

        public static long ReadInt64LittleEndian(ReadOnlySpan<byte> source) => unchecked((long)ReadUInt64LittleEndian(source));

        public static void WriteInt64LittleEndian(Span<byte> destination, long value) => WriteUInt64LittleEndian(destination, unchecked((ulong)value));

        public static bool TryReadInt64LittleEndian(ReadOnlySpan<byte> source, out long value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadInt64LittleEndian(source);
            return true;
        }

        public static bool TryWriteInt64LittleEndian(Span<byte> destination, long value)
        {
            if (destination.Length < 8) return false;
            WriteInt64LittleEndian(destination, value);
            return true;
        }

        public static ulong ReadUInt64LittleEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 8);
            return (ulong)bytes[0] | ((ulong)bytes[1] << 8) | ((ulong)bytes[2] << 16) | ((ulong)bytes[3] << 24) | ((ulong)bytes[4] << 32) | ((ulong)bytes[5] << 40) | ((ulong)bytes[6] << 48) | ((ulong)bytes[7] << 56);
        }

        public static void WriteUInt64LittleEndian(Span<byte> destination, ulong value)
        {
            Span<byte> bytes = destination.Slice(0, 8);
            bytes[0] = unchecked((byte)value);
            bytes[1] = unchecked((byte)(value >> 8));
            bytes[2] = unchecked((byte)(value >> 16));
            bytes[3] = unchecked((byte)(value >> 24));
            bytes[4] = unchecked((byte)(value >> 32));
            bytes[5] = unchecked((byte)(value >> 40));
            bytes[6] = unchecked((byte)(value >> 48));
            bytes[7] = unchecked((byte)(value >> 56));
        }

        public static bool TryReadUInt64LittleEndian(ReadOnlySpan<byte> source, out ulong value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadUInt64LittleEndian(source);
            return true;
        }

        public static bool TryWriteUInt64LittleEndian(Span<byte> destination, ulong value)
        {
            if (destination.Length < 8) return false;
            WriteUInt64LittleEndian(destination, value);
            return true;
        }

        public static nint ReadIntPtrLittleEndian(ReadOnlySpan<byte> source) => unchecked((nint)ReadUInt64LittleEndian(source));

        public static void WriteIntPtrLittleEndian(Span<byte> destination, nint value) => WriteUInt64LittleEndian(destination, unchecked((ulong)value));

        public static bool TryReadIntPtrLittleEndian(ReadOnlySpan<byte> source, out nint value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadIntPtrLittleEndian(source);
            return true;
        }

        public static bool TryWriteIntPtrLittleEndian(Span<byte> destination, nint value)
        {
            if (destination.Length < 8) return false;
            WriteIntPtrLittleEndian(destination, value);
            return true;
        }

        public static nuint ReadUIntPtrLittleEndian(ReadOnlySpan<byte> source) => unchecked((nuint)ReadUInt64LittleEndian(source));

        public static void WriteUIntPtrLittleEndian(Span<byte> destination, nuint value) => WriteUInt64LittleEndian(destination, unchecked((ulong)value));

        public static bool TryReadUIntPtrLittleEndian(ReadOnlySpan<byte> source, out nuint value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadUIntPtrLittleEndian(source);
            return true;
        }

        public static bool TryWriteUIntPtrLittleEndian(Span<byte> destination, nuint value)
        {
            if (destination.Length < 8) return false;
            WriteUIntPtrLittleEndian(destination, value);
            return true;
        }

        public static float ReadSingleLittleEndian(ReadOnlySpan<byte> source) => SingleFromBits(ReadUInt32LittleEndian(source));

        public static void WriteSingleLittleEndian(Span<byte> destination, float value) => WriteUInt32LittleEndian(destination, SingleBits(value));

        public static bool TryReadSingleLittleEndian(ReadOnlySpan<byte> source, out float value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadSingleLittleEndian(source);
            return true;
        }

        public static bool TryWriteSingleLittleEndian(Span<byte> destination, float value)
        {
            if (destination.Length < 4) return false;
            WriteSingleLittleEndian(destination, value);
            return true;
        }

        public static double ReadDoubleLittleEndian(ReadOnlySpan<byte> source) => DoubleFromBits(ReadUInt64LittleEndian(source));

        public static void WriteDoubleLittleEndian(Span<byte> destination, double value) => WriteUInt64LittleEndian(destination, DoubleBits(value));

        public static bool TryReadDoubleLittleEndian(ReadOnlySpan<byte> source, out double value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadDoubleLittleEndian(source);
            return true;
        }

        public static bool TryWriteDoubleLittleEndian(Span<byte> destination, double value)
        {
            if (destination.Length < 8) return false;
            WriteDoubleLittleEndian(destination, value);
            return true;
        }

        public static short ReadInt16BigEndian(ReadOnlySpan<byte> source) => unchecked((short)ReadUInt16BigEndian(source));

        public static void WriteInt16BigEndian(Span<byte> destination, short value) => WriteUInt16BigEndian(destination, unchecked((ushort)value));

        public static bool TryReadInt16BigEndian(ReadOnlySpan<byte> source, out short value)
        {
            if (source.Length < 2)
            {
                value = default;
                return false;
            }
            value = ReadInt16BigEndian(source);
            return true;
        }

        public static bool TryWriteInt16BigEndian(Span<byte> destination, short value)
        {
            if (destination.Length < 2) return false;
            WriteInt16BigEndian(destination, value);
            return true;
        }

        public static ushort ReadUInt16BigEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 2);
            return unchecked((ushort)(((uint)bytes[0] << 8) | (uint)bytes[1]));
        }

        public static void WriteUInt16BigEndian(Span<byte> destination, ushort value)
        {
            Span<byte> bytes = destination.Slice(0, 2);
            bytes[0] = unchecked((byte)(value >> 8));
            bytes[1] = unchecked((byte)value);
        }

        public static bool TryReadUInt16BigEndian(ReadOnlySpan<byte> source, out ushort value)
        {
            if (source.Length < 2)
            {
                value = default;
                return false;
            }
            value = ReadUInt16BigEndian(source);
            return true;
        }

        public static bool TryWriteUInt16BigEndian(Span<byte> destination, ushort value)
        {
            if (destination.Length < 2) return false;
            WriteUInt16BigEndian(destination, value);
            return true;
        }

        public static int ReadInt32BigEndian(ReadOnlySpan<byte> source) => unchecked((int)ReadUInt32BigEndian(source));

        public static void WriteInt32BigEndian(Span<byte> destination, int value) => WriteUInt32BigEndian(destination, unchecked((uint)value));

        public static bool TryReadInt32BigEndian(ReadOnlySpan<byte> source, out int value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadInt32BigEndian(source);
            return true;
        }

        public static bool TryWriteInt32BigEndian(Span<byte> destination, int value)
        {
            if (destination.Length < 4) return false;
            WriteInt32BigEndian(destination, value);
            return true;
        }

        public static uint ReadUInt32BigEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 4);
            return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | (uint)bytes[3];
        }

        public static void WriteUInt32BigEndian(Span<byte> destination, uint value)
        {
            Span<byte> bytes = destination.Slice(0, 4);
            bytes[0] = unchecked((byte)(value >> 24));
            bytes[1] = unchecked((byte)(value >> 16));
            bytes[2] = unchecked((byte)(value >> 8));
            bytes[3] = unchecked((byte)value);
        }

        public static bool TryReadUInt32BigEndian(ReadOnlySpan<byte> source, out uint value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadUInt32BigEndian(source);
            return true;
        }

        public static bool TryWriteUInt32BigEndian(Span<byte> destination, uint value)
        {
            if (destination.Length < 4) return false;
            WriteUInt32BigEndian(destination, value);
            return true;
        }

        public static long ReadInt64BigEndian(ReadOnlySpan<byte> source) => unchecked((long)ReadUInt64BigEndian(source));

        public static void WriteInt64BigEndian(Span<byte> destination, long value) => WriteUInt64BigEndian(destination, unchecked((ulong)value));

        public static bool TryReadInt64BigEndian(ReadOnlySpan<byte> source, out long value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadInt64BigEndian(source);
            return true;
        }

        public static bool TryWriteInt64BigEndian(Span<byte> destination, long value)
        {
            if (destination.Length < 8) return false;
            WriteInt64BigEndian(destination, value);
            return true;
        }

        public static ulong ReadUInt64BigEndian(ReadOnlySpan<byte> source)
        {
            ReadOnlySpan<byte> bytes = source.Slice(0, 8);
            return ((ulong)bytes[0] << 56) | ((ulong)bytes[1] << 48) | ((ulong)bytes[2] << 40) | ((ulong)bytes[3] << 32) | ((ulong)bytes[4] << 24) | ((ulong)bytes[5] << 16) | ((ulong)bytes[6] << 8) | (ulong)bytes[7];
        }

        public static void WriteUInt64BigEndian(Span<byte> destination, ulong value)
        {
            Span<byte> bytes = destination.Slice(0, 8);
            bytes[0] = unchecked((byte)(value >> 56));
            bytes[1] = unchecked((byte)(value >> 48));
            bytes[2] = unchecked((byte)(value >> 40));
            bytes[3] = unchecked((byte)(value >> 32));
            bytes[4] = unchecked((byte)(value >> 24));
            bytes[5] = unchecked((byte)(value >> 16));
            bytes[6] = unchecked((byte)(value >> 8));
            bytes[7] = unchecked((byte)value);
        }

        public static bool TryReadUInt64BigEndian(ReadOnlySpan<byte> source, out ulong value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadUInt64BigEndian(source);
            return true;
        }

        public static bool TryWriteUInt64BigEndian(Span<byte> destination, ulong value)
        {
            if (destination.Length < 8) return false;
            WriteUInt64BigEndian(destination, value);
            return true;
        }

        public static nint ReadIntPtrBigEndian(ReadOnlySpan<byte> source) => unchecked((nint)ReadUInt64BigEndian(source));

        public static void WriteIntPtrBigEndian(Span<byte> destination, nint value) => WriteUInt64BigEndian(destination, unchecked((ulong)value));

        public static bool TryReadIntPtrBigEndian(ReadOnlySpan<byte> source, out nint value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadIntPtrBigEndian(source);
            return true;
        }

        public static bool TryWriteIntPtrBigEndian(Span<byte> destination, nint value)
        {
            if (destination.Length < 8) return false;
            WriteIntPtrBigEndian(destination, value);
            return true;
        }

        public static nuint ReadUIntPtrBigEndian(ReadOnlySpan<byte> source) => unchecked((nuint)ReadUInt64BigEndian(source));

        public static void WriteUIntPtrBigEndian(Span<byte> destination, nuint value) => WriteUInt64BigEndian(destination, unchecked((ulong)value));

        public static bool TryReadUIntPtrBigEndian(ReadOnlySpan<byte> source, out nuint value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadUIntPtrBigEndian(source);
            return true;
        }

        public static bool TryWriteUIntPtrBigEndian(Span<byte> destination, nuint value)
        {
            if (destination.Length < 8) return false;
            WriteUIntPtrBigEndian(destination, value);
            return true;
        }

        public static float ReadSingleBigEndian(ReadOnlySpan<byte> source) => SingleFromBits(ReadUInt32BigEndian(source));

        public static void WriteSingleBigEndian(Span<byte> destination, float value) => WriteUInt32BigEndian(destination, SingleBits(value));

        public static bool TryReadSingleBigEndian(ReadOnlySpan<byte> source, out float value)
        {
            if (source.Length < 4)
            {
                value = default;
                return false;
            }
            value = ReadSingleBigEndian(source);
            return true;
        }

        public static bool TryWriteSingleBigEndian(Span<byte> destination, float value)
        {
            if (destination.Length < 4) return false;
            WriteSingleBigEndian(destination, value);
            return true;
        }

        public static double ReadDoubleBigEndian(ReadOnlySpan<byte> source) => DoubleFromBits(ReadUInt64BigEndian(source));

        public static void WriteDoubleBigEndian(Span<byte> destination, double value) => WriteUInt64BigEndian(destination, DoubleBits(value));

        public static bool TryReadDoubleBigEndian(ReadOnlySpan<byte> source, out double value)
        {
            if (source.Length < 8)
            {
                value = default;
                return false;
            }
            value = ReadDoubleBigEndian(source);
            return true;
        }

        public static bool TryWriteDoubleBigEndian(Span<byte> destination, double value)
        {
            if (destination.Length < 8) return false;
            WriteDoubleBigEndian(destination, value);
            return true;
        }

        public static byte ReverseEndianness(byte value) => value;

        public static sbyte ReverseEndianness(sbyte value) => value;

        public static short ReverseEndianness(short value) => unchecked((short)ReverseEndianness(unchecked((ushort)value)));

        public static ushort ReverseEndianness(ushort value) => unchecked((ushort)((value << 8) | (value >> 8)));

        public static int ReverseEndianness(int value) => unchecked((int)ReverseEndianness(unchecked((uint)value)));

        public static uint ReverseEndianness(uint value) => ((value & 0xffu) << 24) | ((value & 0xff00u) << 8) | ((value & 0xff0000u) >> 8) | ((value & 0xff000000u) >> 24);

        public static long ReverseEndianness(long value) => unchecked((long)ReverseEndianness(unchecked((ulong)value)));

        public static ulong ReverseEndianness(ulong value) => ((value & 0xffUL) << 56) | ((value & 0xff00UL) << 40) | ((value & 0xff0000UL) << 24) | ((value & 0xff000000UL) << 8) | ((value & 0xff00000000UL) >> 8) | ((value & 0xff0000000000UL) >> 24) | ((value & 0xff000000000000UL) >> 40) | ((value & 0xff00000000000000UL) >> 56);

        public static nint ReverseEndianness(nint value) => unchecked((nint)ReverseEndianness(unchecked((ulong)value)));

        public static nuint ReverseEndianness(nuint value) => unchecked((nuint)ReverseEndianness(unchecked((ulong)value)));

        // Trusted embedded declarations use raw bitcasts, independent of source BitConverter types.

        private static uint SingleBits(float value) => default;

        private static float SingleFromBits(uint value) => default;

        private static ulong DoubleBits(double value) => default;

        private static double DoubleFromBits(ulong value) => default;
    }
}
