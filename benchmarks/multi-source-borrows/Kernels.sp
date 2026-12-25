namespace Sharpest.MultiSourceBorrows;

public struct Coord { public int X; public int Y; }
public class Node { public int Value; }

public static class Kernels
{
    static ref int Select(ref int a,ref int b,bool choose) { if(choose) return ref a; return ref b; }
    static ref int Field(ref Coord p,bool choose) { if(choose) return ref p.X; return ref p.Y; }
    static ref Node OwnedSource(ref Node a,ref Node b,bool choose) { if(choose) return ref a; return ref b; }

    public static int Scalar(int rounds,int seed)
    {
        int a=seed&65535;
        int b=3;
        for(int i=0;i<rounds;i++)
        {
            ref int r=ref Select(ref a,ref b,(i&1)==0);
            r=(r*17+i)&65535;
        }
        return a^b;
    }

    public static int Fields(int rounds,int seed)
    {
        Coord p=new() { X=seed&65535,Y=3 };
        for(int i=0;i<rounds;i++)
        {
            ref int r=ref Field(ref p,(i&1)==0);
            r=(r*17+i)&65535;
        }
        return p.X^p.Y;
    }

    public static int Owned(int rounds,int seed)
    {
        Node a=new() { Value=seed&65535 };
        Node b=new() { Value=3 };
        for(int i=0;i<rounds;i++)
        {
            ref Node r=ref OwnedSource(ref a,ref b,(i&1)==0);
            r.Value=(r.Value*17+i)&65535;
        }
        return a.Value^b.Value;
    }
}
