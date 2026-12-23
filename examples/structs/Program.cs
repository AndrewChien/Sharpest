struct Point
{
    public int X;
    public int Y;
}

struct Rectangle
{
    public bool Enabled;
    public Point Min;
    public Point Max;
}

static class Program
{
    static int Area(Rectangle rectangle) => rectangle.Enabled
        ? (rectangle.Max.X - rectangle.Min.X) * (rectangle.Max.Y - rectangle.Min.Y) : 0;

    static int Main()
    {
        Rectangle original = new()
        {
            Enabled = true,
            Min = new() { X = 1, Y = 2 },
            Max = new() { X = 8, Y = 6 }
        };
        Rectangle copy = original;
        copy.Max.X++;
        return Area(original) == 28 && Area(copy) == 32 ? 0 : 1;
    }
}
