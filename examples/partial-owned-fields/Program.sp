class Leaf { public int Value; }
class Box { public Leaf Child; public int Tag; }
struct Pair { public Leaf Left; public Leaf Right; public int Tag; }

static class Program
{
    static Leaf Detach(Box box) => box.Child;
    static int Sum(in Leaf left,in Leaf right) => left.Value+right.Value;

    static int Main()
    {
        Pair pair;
        pair.Right=new() { Value=4 };
        pair.Tag=7;
        pair.Left=Detach(new() { Child=new() { Value=3 } });
        Leaf left=pair.Left;
        int before=Sum(in left,in pair.Right);
        pair.Left=new() { Value=9 };
        Pair moved=pair;
        return before==7 && Sum(in moved.Left,in moved.Right)==13 && moved.Tag==7 ? 0 : 1;
    }
}
