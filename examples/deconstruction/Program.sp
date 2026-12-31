readonly record struct Point(int X, int Y);

struct Mutable
{
    public int X;
    public int Y;

    public void Deconstruct(out int x, out int y)
    {
        x = X;
        y = Y;
        X++;
    }
}

struct Packet<T> where T : unmanaged
{
    public T Value;
}

static class PacketExtensions
{
    public static void Deconstruct<T>(this Packet<T> packet, out T value, out int tag) where T : unmanaged
    {
        value = packet.Value;
        tag = 4;
    }
}

class Leaf
{
    public int Value;
}

class Factory
{
    public void Deconstruct(out Leaf first, out Leaf second)
    {
        first = new Leaf { Value = 3 };
        second = new Leaf { Value = 4 };
    }
}

static class Program
{
    static int Main()
    {
        var (x, y) = new Point(3, 4);
        var ((nestedX, nestedY), tag) = (new Point(3, 4), 7);
        Mutable source = new() { X = 3, Y = 4 };
        (int snapshotX, int snapshotY) = source;
        int left = 0, right = 0;
        var result = ((left, right) = new Point(3, 4));
        var (item, code) = new Packet<int> { Value = 3 };
        Factory factory = new();
        var (_, kept) = factory;
        return x + y == 7 && nestedX + nestedY == tag &&
            source.X == 3 && snapshotX + snapshotY == 7 &&
            left + right == 7 && result.left + result.right == 7 &&
            item + code == 7 && kept.Value == 4 ? 0 : 1;
    }
}
