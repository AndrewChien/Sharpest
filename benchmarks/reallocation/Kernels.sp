using System.Collections.Generic;
namespace Sharpest.Reallocation;
public static class Kernels
{
    static int Read(in int[] a)
    {
        int sum=0;
        for(int i=0;i<a.Length;i++) sum=(sum+(i+1)*a[i])&65535;
        return sum;
    }
    public static int Grow(int count,int seed)
    {
        if(count<0) count=0;
        List<int> a=new();
        for(int i=0;i<count;i++) a.Add((seed+i*17)&65535);
        int sum=0;
        for(int i=0;i<a.Count;i++) sum=(sum+(i+1)*a[i])&65535;
        return sum;
    }
    public static int Shrink(int count,int seed)
    {
        if(count<0) count=0;
        List<int> a=new(count*2+1);
        for(int i=0;i<count;i++) a.Add((seed+i*17)&65535);
        return Read(a.IntoArray());
    }
}
