using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Sharpest.MultiSourceBorrows;

public static class RetainedKernels
{
    static ref Node Select(ref Node a,ref Node b,bool choose) => ref(choose?ref a:ref b);

    public static int Retained(int count,int seed)
    {
        if(count<=0) return seed&65535;
        List<Node> a=new(count);
        List<Node> b=new(count);
        for(int i=0;i<count;i++)
        {
            a.Add(new() { Value=(seed+13*i)&65535 });
            b.Add(new() { Value=(seed+17*i+3)&65535 });
        }
        int sum=seed&65535;
        Span<Node> left=CollectionsMarshal.AsSpan(a);
        Span<Node> right=CollectionsMarshal.AsSpan(b);
        for(int i=0;i<count;i++)
        {
            ref Node r=ref Select(ref left[i],ref right[i],((i+seed)&1)==0);
            r.Value=(r.Value*17+i)&65535;
            sum=(sum*17+left[i].Value+3*right[i].Value)&65535;
        }
        return sum;
    }
}
