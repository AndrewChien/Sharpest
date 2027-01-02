using System;
using System.Buffers.Binary;

namespace Sharpest.Binary;

public static class Api
{
    public static uint Read32Little(ReadOnlySpan<byte> source) => BinaryPrimitives.ReadUInt32LittleEndian(source);
    public static uint Read32Big(ReadOnlySpan<byte> source) => BinaryPrimitives.ReadUInt32BigEndian(source);
    public static int TryDecode(ReadOnlySpan<byte> source, out double value)
        => BinaryPrimitives.TryReadDoubleBigEndian(source, out value) ? 1 : 0;
    public static int TryEncode(Span<byte> destination, double value)
        => BinaryPrimitives.TryWriteDoubleBigEndian(destination, value) ? 1 : 0;
    public static ulong Reverse(ulong value) => BinaryPrimitives.ReverseEndianness(value);

    public static int Run()
    {
        Span<byte> packet=stackalloc byte[12];
        packet.Fill(0xa5);
        BinaryPrimitives.WriteUInt32BigEndian(packet.Slice(1,4),0x89abcdefu);
        if(Read32Big(packet.Slice(1))!=0x89abcdefu || Read32Little(packet.Slice(1))!=0xefcdab89u)return 1;
        if(packet[0]!=0xa5 || packet[5]!=0xa5)return 2;
        double value=BitConverter.UInt64BitsToDouble(0x7ff8123456789abcUL);
        int written=TryEncode(packet.Slice(1,8),value);
        int read=TryDecode(packet.Slice(1,8),out double decoded);
        if(written!=1 || read!=1 || BitConverter.DoubleToUInt64Bits(decoded)!=0x7ff8123456789abcUL)return 3;
        bool shortRead=BinaryPrimitives.TryReadDoubleLittleEndian(packet.Slice(0,7),out decoded);
        if(shortRead || BitConverter.DoubleToUInt64Bits(decoded)!=0)return 4;
        packet.Fill(0x5a);
        bool shortWrite=BinaryPrimitives.TryWriteInt64LittleEndian(packet.Slice(2,7),long.MinValue);
        if(shortWrite)return 5;
        for(int i=0;i<packet.Length;i++)if(packet[i]!=0x5a)return 6;
        return Reverse(0x0123456789abcdefUL)==0xefcdab8967452301UL ? 0 : 7;
    }
}
