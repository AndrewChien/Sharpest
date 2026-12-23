using System;
namespace Sharpest.Spans;

public struct Point { public int X; public int Y; }
public static class Kernels
{
    static Span<int> IntegersWindow(Span<int> values,int start) => values.Slice(start);
    static Span<Point> PointsWindow(Span<Point> values,int start) => values.Slice(start);
    static void FillIntegers(Span<int> values,int seed)
    {
        for(int i=0;i<values.Length;i++) values[i]=(seed+i*17)&65535;
    }
    static void FillPoints(Span<Point> values,int seed)
    {
        for(int i=0;i<values.Length;i++) values[i]=new() { X=(seed+i*17)&65535,Y=(seed-i*3)&65535 };
    }
    public static int Integers(int count,int seed)
    {
        if(count<0) return -1;
        int[] buffer=new int[count];
        Span<int> writable=buffer;
        FillIntegers(writable,seed);
        ReadOnlySpan<int> values=IntegersWindow(writable,count/4);
        int sum=0;
        for(int i=values.Length-1;i>=0;i--) sum=(sum+values[i])&65535;
        return sum;
    }

    public static int Points(int count,int seed)
    {
        if(count<0) return -1;
        Point[] buffer=new Point[count];
        Span<Point> writable=buffer;
        FillPoints(writable,seed);
        ReadOnlySpan<Point> values=PointsWindow(writable,count/4);
        int sum=0;
        for(int i=values.Length-1;i>=0;i--) sum=(sum+(values[i].X^values[i].Y))&65535;
        return sum;
    }
}
