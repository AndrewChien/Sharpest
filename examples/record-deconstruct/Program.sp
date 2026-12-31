interface IPoint
{
    void Deconstruct(out int left, out int right);
}

readonly record struct Point(int X, int Y) : IPoint
{
    public void Deconstruct(out int first, out int second)
    {
        first = X + 2;
        second = Y + 2;
    }

    public void Deconstruct(out int a, out int b, out int c)
    {
        a = X;
        b = Y;
        c = 0;
    }
}

readonly record struct Pair<T>(T Value, int Tag) where T : unmanaged
{
    public void Deconstruct(out T value, out int tag)
    {
        value = Value;
        tag = Tag + 4;
    }
}

static class Program
{
    static int Read<T>(T value) where T : unmanaged, IPoint =>
        value is (left: var a, right: var b) ? a + b : 0;

    static int Main()
    {
        Point point = new(1, 2);
        var (a, b) = point;
        int x = 0;
        int y = 0;
        (x, y) = point;
        var (originalX, originalY, tag) = point;
        Pair<int> pair = new(3, 0);
        var (value, extra) = pair;
        return a + b == 7 && x + y == 7 && originalX + originalY + tag == 3 &&
            value + extra == 7 && Read(point) == 7 &&
            point is (first: 3, second: 4) && point.X == 1 && point.Y == 2 ? 0 : 1;
    }
}
