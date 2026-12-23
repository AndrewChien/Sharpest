namespace Sharpest.Arrays;

public struct Point { public int X; public int Y; }
public static class Kernels
{
    public static int Integers(int count,int seed)
    {
        if(count<0) return -1;
        int[] values=new int[count];
        for(int i=0;i<values.Length;i++) values[i]=(seed+i*17)&65535;
        int sum=0;
        for(int i=values.Length-1;i>=0;i--) sum=(sum+values[i])&65535;
        return sum;
    }

    public static int Points(int count,int seed)
    {
        if(count<0) return -1;
        Point[] values=new Point[count];
        for(int i=0;i<values.Length;i++) values[i]=new() { X=(seed+i*17)&65535,Y=(seed-i*3)&65535 };
        int sum=0;
        for(int i=values.Length-1;i>=0;i--) sum=(sum+(values[i].X^values[i].Y))&65535;
        return sum;
    }
}
