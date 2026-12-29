using System;

namespace Sharpest.Numerics.Native;

public static class Api
{
    // Capacity failure leaves the destination unchanged; out values are always assigned.
    public static int Transform(ReadOnlySpan<int> source,Span<int> destination,int seed,
        out int written,out int checksum)
    {
        written=0;
        checksum=seed;
        if(destination.Length<source.Length) return 0;
        for(int i=0;i<source.Length;i++)
        {
            int value=source[i]*33+seed+i;
            destination[i]=value;
            checksum+=value;
        }
        written=source.Length;
        return 1;
    }
}
