public struct Point { public int X; public int Y; }
public struct Owner { public Point[] Values; }
public static class Program
{
    static int Sum(in Point[] values)
    {
        int sum=0;
        for(int i=0;i<values.Length;i++) sum+=values[i].X+values[i].Y;
        return sum;
    }
    public static int Main()
    {
        int count=4;
        Owner owner=new() { Values=new Point[count] };
        for(int i=0;i<owner.Values.Length;i++)
        {
            ref Point point=ref owner.Values[i];
            point.X=i+1;
            point.Y=point.X*2;
        }
        return Sum(in owner.Values)-30;
    }
}
