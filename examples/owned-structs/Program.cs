class Leaf { public int Value; }
struct Pair { public Leaf Left; public Leaf Right; }
class State { public Pair Pair; public int Tag; }

static class Program
{
    static Pair Make(int value) => new()
    {
        Left=new() { Value=value },
        Right=new() { Value=value+1 }
    };

    static Pair Swap(ref Pair pair,int next)
    {
        Pair old=pair;
        pair=Make(next);
        return old;
    }

    static int Sum(in Pair pair) => pair.Left.Value+pair.Right.Value;

    static int Main()
    {
        State state=new() { Pair=Make(3), Tag=10 };
        Pair old=Swap(ref state.Pair,7);
        state.Pair.Left=new() { Value=9 };
        Pair moved=old;
        return Sum(in moved)==7 && Sum(in state.Pair)==17 && state.Tag==10 ? 0 : 1;
    }
}
