namespace Sharpest.BorrowProjection;

class Node { public int Value; }
struct Pair { public Node Left; public Node Right; }

public static class Kernels
{
    static Node Make(int value) => new() { Value=value };
    static Pair NewPair(int left,int right) => new() { Left=Make(left),Right=Make(right) };
    static ref Pair Pick(ref Pair a,ref Pair b,bool choose) => ref(choose?ref a:ref b);

    public static int Fields(int count,int seed)
    {
        Pair a=NewPair(seed&65535,3);
        Pair b=NewPair(5,7);
        for(int i=0;i<count;i++)
        {
            ref Pair selected=ref Pick(ref a,ref b,(i&1)==0);
            Node old=selected.Left;
            selected.Left=Make((old.Value*17+i)&65535);
        }
        return a.Left.Value^a.Right.Value^b.Left.Value^b.Right.Value;
    }

    public static int Rebuild(int count,int seed)
    {
        Pair a=NewPair(seed&65535,3);
        Pair b=NewPair(5,7);
        for(int i=0;i<count;i++)
        {
            ref Pair selected=ref Pick(ref a,ref b,(i&1)==0);
            Pair old=selected;
            selected.Left=Make((old.Left.Value*17+i)&65535);
            selected.Right=Make((old.Right.Value+i+3)&65535);
        }
        return a.Left.Value^a.Right.Value^b.Left.Value^b.Right.Value;
    }
}
