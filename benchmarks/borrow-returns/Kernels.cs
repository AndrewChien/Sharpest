namespace Sharpest.BorrowReturns;

public struct Coord { public int X; public int Y; }
public class Node { public int Value; }
public struct Owner { public Node Child; public int Tag; }
public class Holder { public Owner Value; }

public static class Kernels
{
    static ref int Identity(ref int value) => ref value;
    static ref readonly int FrozenInt(in int value,int depth)
    {
        if(depth<=0) return ref value;
        return ref FrozenInt(in value,depth-1);
    }
    static ref int X(ref Coord value) => ref value.X;
    static ref int Y(ref Coord value) => ref value.Y;
    static ref Owner GetOwner(ref Holder holder) => ref holder.Value;
    static ref int OwnedX(ref Holder holder) => ref GetOwner(ref holder).Child.Value;
    static ref int OwnedY(ref Holder holder) => ref holder.Value.Tag;
    static ref readonly Holder FrozenHolder(in Holder holder) => ref holder;

    public static int Scalar(int rounds,int seed)
    {
        int value=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            ref int alias=ref Identity(ref value);
            alias=(alias*17+i)&65535;
        }
        ref readonly int frozen=ref FrozenInt(in value,3);
        return frozen;
    }

    public static int Fields(int rounds,int seed)
    {
        Coord value=new() { X=seed&65535,Y=3 };
        for(int i=0;i<rounds;i++)
        {
            int x=X(ref value);
            int y=Y(ref value);
            int next=(x+y+i)&65535;
            X(ref value)=(next*17)&65535;
            Y(ref value)=(next+3)&65535;
        }
        return value.X^value.Y;
    }

    public static int Owned(int rounds,int seed)
    {
        Holder holder=new() { Value=new() { Child=new() { Value=seed&65535 },Tag=3 } };
        for(int i=0;i<rounds;i++)
        {
            int x=OwnedX(ref holder);
            int y=OwnedY(ref holder);
            int next=(x+y+i)&65535;
            OwnedX(ref holder)=(next*17)&65535;
            OwnedY(ref holder)=(next+3)&65535;
        }
        ref readonly Holder frozen=ref FrozenHolder(in holder);
        return frozen.Value.Child.Value^frozen.Value.Tag;
    }
}
