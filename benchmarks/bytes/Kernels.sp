using System;
namespace Sharpest.Bytes;

public struct ByteTriple { public byte A; public byte B; public byte C; }
public struct Mixed { public byte A; public int Number; public byte B; }

public static class Kernels
{
    public static int Checksum(int count, int seed)
    {
        if (count < 0) return -1;
        byte[] values=new byte[count];
        for (int i=0;i<count;i++) values[i]=(byte)((seed+i*17)&255);
        ReadOnlySpan<byte> data=values;
        int sum=0;
        foreach (byte value in data) sum=(sum+value)&65535;
        return sum;
    }

    public static int Parse(int count, int seed)
    {
        if (count < 0) return -1;
        byte[] values=new byte[count];
        for (int i=0;i<count;i++)
            values[i]=(i&7)==7 ? (byte)44 : (byte)(48+((i+seed)&7));
        ReadOnlySpan<byte> data=values;
        int number=0,sum=0;
        foreach (byte value in data)
        {
            if (value>=48 && value<=57) number=(number*10+value-48)&65535;
            else { sum=(sum+number)&65535; number=0; }
        }
        return (sum+number)&65535;
    }
}
