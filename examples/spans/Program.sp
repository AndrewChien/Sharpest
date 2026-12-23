using System;
public struct Point { public int X; public int Y; }
public static class Program
{
    static void Fill(Span<Point> points)
    {
        for(int i=0;i<points.Length;i++)
        {
            ref Point point=ref points[i];
            point.X=i+1;
            point.Y=point.X*2;
        }
    }
    static ReadOnlySpan<Point> Tail(ReadOnlySpan<Point> points) => points.Slice(1);
    static int Sum(ReadOnlySpan<Point> points)
    {
        int sum=0;
        for(int i=0;i<points.Length;i++) sum+=points[i].X+points[i].Y;
        return sum;
    }
    public static int Main()
    {
        Point[] points=new Point[4];
        Span<Point> writable=points;
        Fill(writable);
        ReadOnlySpan<Point> tail=Tail(writable);
        return Sum(tail)-27;
    }
}
