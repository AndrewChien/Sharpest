using System;
using System.Runtime.CompilerServices;

public static class SpanCopy
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Consume(char[] value,int seed)
    {
        int sum=seed;
        for(int i=0;i<value.Length;i++)sum+=value[i]^seed;
        return sum;
    }

    public static int Clone(ReadOnlySpan<char> source,int seed)
    {
        char[] destination=new char[source.Length];
        for(int i=0;i<source.Length;i++)destination[i]=source[i];
        return Consume(destination,seed);
    }
}
