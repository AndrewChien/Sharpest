class Leaf
{
    public int Value;
}

class Node
{
    public Leaf Child;
    public int Tag;
}

static class Program
{
    static int Read(in Node node) => node.Child.Value+node.Tag;
    static Node Pass(Node node) => node;

    static Leaf Replace(ref Leaf child,int next)
    {
        Leaf old=child;
        child=new() { Value=next };
        return old;
    }

    static int Main()
    {
        Node current=new() { Child=new() { Value=40 }, Tag=2 };
        Leaf old=Replace(ref current.Child,42);
        Node moved=Pass(current);
        return Read(in moved)+old.Value==84 ? 0 : 1;
    }
}
