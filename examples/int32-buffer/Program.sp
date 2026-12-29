using System;
using Sharpest.Numerics.Native;

static class Program
{
    public static int Main()
    {
        int[] source=new int[]{0,1,-1,2147483647,-2147483648};
        int[] destination=new int[7];
        int status=Api.Transform(source,destination,7,out int written,out int checksum);
        if(status!=1 || written!=5 || checksum!=19) return 1;
        int[] expected=new int[]{7,41,-24,2147483625,-2147483637,0,0};
        for(int i=0;i<destination.Length;i++) if(destination[i]!=expected[i]) return 2;
        Span<int> shortDestination=destination.AsSpan(0,4);
        if(Api.Transform(source,shortDestination,7,out written,out checksum)!=0 || written!=0 || checksum!=7) return 3;
        for(int i=0;i<destination.Length;i++) if(destination[i]!=expected[i]) return 4;
        return 0;
    }
}
