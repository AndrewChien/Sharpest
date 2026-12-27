using System;

public static class Program
{
    static int Sum(ReadOnlySpan<int> values)
    {
        int total=0;
        foreach(int value in values) total+=value;
        return total;
    }

    public static int Main()
    {
        Span<int> values=stackalloc int[8];
        values[2..6].Fill(7);
        if(Sum(values)!=28 || values[0]!=0 || values[^1]!=0) return 1;

        ReadOnlySpan<byte> header=stackalloc byte[]{83,80};
        if(header[0]!=83 || header[1]!=80) return 2;

        for(int i=0;i<4;i++)
        {
            Span<int> local=stackalloc[]{i,i+1};
            if(Sum(local)!=i*2+1) return 3;
        }
        return 0;
    }
}
