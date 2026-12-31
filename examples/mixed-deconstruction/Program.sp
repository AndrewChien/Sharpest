readonly record struct Point(int X, int Y);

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
    static int Take(Leaf value) => value.Value;

    static int Main()
    {
        int existing = 0;
        (existing, int added) = new Point(3, 4);

        int tag = 0;
        (tag, var (left, right)) = (7, (3, 4));

        Leaf old = new() { Value = 8 };
        (old, var fresh) = new Factory();

        int sum = 0;
        for ((existing, int index) = (3, 4); index < 6; index++)
            sum += existing;

        return existing + added == 7 && left + right == tag && sum == 6 &&
            Take(old) + Take(fresh) == 7 ? 0 : 1;
    }
}
