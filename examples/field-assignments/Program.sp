class Leaf { public int Value; }
class Box { public Leaf Child; public int Tag; }
struct Pair { public Leaf Left; public Leaf Right; }

static class Program
{
    public static int Main()
    {
        Pair pair=new() { Left=new() { Value=2 }, Right=new() { Value=3 } };
        pair.Left=pair.Right;
        pair.Right=new() { Value=5 };
        Box box=new() { Child=new() { Value=7 }, Tag=1 };
        box.Child=box.Child;
        box.Tag=(box.Child.Value=11);
        return pair.Left.Value==3 && pair.Right.Value==5 && box.Tag==11 && box.Child.Value==11 ? 0 : 1;
    }
}
