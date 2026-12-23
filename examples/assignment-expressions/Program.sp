class Leaf { public int Value; }
struct Pair { public Leaf Left; public Leaf Right; }

static class Program
{
    static int Read(in Leaf leaf) => leaf.Value;

    static int Main()
    {
        Pair pair=new() { Left=new() { Value=1 }, Right=new() { Value=2 } };
        Leaf retained=pair.Left=pair.Right;
        pair.Right=new() { Value=5 };
        int snapshot=Read(pair.Left=new() { Value=7 });
        return retained.Value+pair.Right.Value+snapshot+pair.Left.Value-21;
    }
}
