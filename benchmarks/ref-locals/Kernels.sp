namespace Sharpest.RefLocals;

public struct Coord { public int X; public int Y; }
public class Node { public int Value; }
public struct Owner { public Node Child; public int Tag; }
public class Holder { public Owner Value; }

public static class Kernels
{
    public static int Scalar(int rounds,int seed)
    {
        int value=seed&65535;
        ref int alias=ref value;
        for(int i=0;i<rounds;i++)
        {
            ref int child=ref alias;
            child=(child*17+i)&65535;
        }
        ref readonly int frozen=ref alias;
        return frozen;
    }

    public static int Fields(int rounds,int seed)
    {
        Coord value=new() { X=seed&65535,Y=3 };
        ref Coord alias=ref value;
        for(int i=0;i<rounds;i++)
        {
            ref int x=ref alias.X;
            ref int y=ref alias.Y;
            int next=(x+y+i)&65535;
            x=(next*17)&65535;
            y=(next+3)&65535;
        }
        return value.X^value.Y;
    }

    public static int Owned(int rounds,int seed)
    {
        Holder holder=new() { Value=new() { Child=new() { Value=seed&65535 },Tag=3 } };
        ref Owner alias=ref holder.Value;
        for(int i=0;i<rounds;i++)
        {
            ref int x=ref alias.Child.Value;
            ref int y=ref alias.Tag;
            int next=(x+y+i)&65535;
            x=(next*17)&65535;
            y=(next+3)&65535;
        }
        ref readonly Owner frozen=ref alias;
        return frozen.Child.Value^frozen.Tag;
    }
}
