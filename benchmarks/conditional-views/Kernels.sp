using System;

namespace Sharpest.ConditionalViews;

public static class Kernels
{
    public static int Read(int count,int seed)
    {
        if(count<0) return -1;
        int[] a=new int[count]; int[] b=new int[count];
        for(int i=0;i<count;i++) { a[i]=(seed+17*i)&65535; b[i]=(seed-3*i)&65535; }
        ReadOnlySpan<int> selected=(seed&1)==0?a:b;
        var tail=selected.Slice(count/4);
        int sum=0;
        for(int i=0;i<tail.Length;i++) sum=(sum+tail[i])&65535;
        return sum;
    }

    public static int Mutate(int count,int seed)
    {
        if(count<0) return -1;
        int[] a=new int[count]; int[] b=new int[count];
        for(int i=0;i<count;i++) { a[i]=(seed+17*i)&65535; b[i]=(seed-3*i)&65535; }
        Span<int> selected=(seed&1)==0?a:b;
        for(int i=0;i<selected.Length;i++) selected[i]=(selected[i]*17+i)&65535;
        int sum=0;
        for(int i=0;i<count;i++) sum=(sum+(a[i]^b[i]))&65535;
        return sum;
    }

    public static int Nested(int count,int seed)
    {
        if(count<0) return -1;
        int[] a=new int[count]; int[] b=new int[count]; int[] c=new int[count];
        for(int i=0;i<count;i++) { a[i]=(seed+17*i)&65535; b[i]=(seed-3*i)&65535; c[i]=(seed^i)&65535; }
        ReadOnlySpan<int> selected=(seed&3)==0?a:((seed&1)==0?b.AsSpan():c.AsSpan());
        var tail=selected.Slice(count/4);
        int sum=0;
        for(int i=0;i<tail.Length;i++) sum=(sum+tail[i])&65535;
        return sum;
    }
}
