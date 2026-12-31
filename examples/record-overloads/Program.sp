interface IPoint
{
    bool Equals(Point other);
    void Deconstruct(out int first, out int second);
}

readonly record struct Point(int X, int Y) : IPoint
{
    public int Sum(int extra) => X + Y + extra;
    public int Sum(bool enabled) => enabled ? X + Y : 0;
    public bool Equals(bool other) => false;
    public int GetHashCode(int extra) => extra;

    public void Deconstruct(out int a, out int b, out int c)
    {
        a = X;
        b = Y;
        c = 0;
    }

    public string ToString(int value) => $"{value}";
    public override string ToString() => $"{X}:{Y}";
}

readonly record struct Box<T>(T Value) where T : unmanaged
{
    public int Pick(T value) => 3;
    public int Pick(int value) => 7;
    public int Read(T value) => Pick(value);
}

static class Program
{
    static int Read<T>(T value, Point other) where T : unmanaged, IPoint
    {
        var (first, second) = value;
        return value.Equals(other) ? first + second : 0;
    }

    static int Main()
    {
        Point point = new(3, 4);
        var (a, b) = point;
        var (x, y, z) = point;
        Box<int> box = new(0);
        string text = point.ToString();
        string number = point.ToString(7);
        return a + b == 7 && x + y + z == 7 && point.Sum(0) == 7 &&
            point.Equals(new Point(3, 4)) && !point.Equals(true) &&
            point.GetHashCode(7) == 7 && Read(point, point) == 7 &&
            box.Pick(1) == 7 && box.Read(1) == 3 && text == "3:4" && number == "7" ? 0 : 1;
    }
}
