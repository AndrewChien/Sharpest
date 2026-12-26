using System;
using System.Runtime.CompilerServices;
using Sharpest.Text;

public static class SpanClone
{
    // Keep ownership across a real call so copying cannot disappear into the checksum loop.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Consume(Utf16String value,int seed)
    {
        int sum=seed;
        for(int i=0;i<value.Length;i++)sum+=value[i]^seed;
        return sum;
    }

    public static int Clone(ReadOnlySpan<char> source,int seed)=>Consume(Utf16String.FromChars(source),seed);
}
