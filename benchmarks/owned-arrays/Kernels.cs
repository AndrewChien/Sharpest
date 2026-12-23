namespace Sharpest.OwnedArrays;

public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
public static class Kernels
{
    static Leaf Make(int n) => new() { Value=n&65535 };
    static Leaf Exchange(ref Leaf target,Leaf value) { Leaf old=target; target=value; return old; }
    static int ReadNodes(in Leaf[] values,int depth)
    {
        if(depth<=0) return (values[0].Value+3*values[1].Value+5*values[2].Value)&65535;
        return (3*ReadNodes(in values,depth-1)+5*ReadNodes(in values,depth-1)+depth)&65535;
    }
    static int ReadEntries(in Entry[] values,int depth)
    {
        if(depth<=0) return (values[0].Left.Value+3*values[0].Right.Value+5*values[1].Left.Value+
                            7*values[1].Right.Value+values[0].Tag+values[1].Tag)&65535;
        return (3*ReadEntries(in values,depth-1)+5*ReadEntries(in values,depth-1)+depth)&65535;
    }
    public static int Nodes(int count,int seed)
    {
        int sum=seed&65535;
        for(int i=0;i<count;i++)
        {
            int n=(seed+i*17)&65535;
            Leaf[] values={ Make(n),Make(n+1),Make(n+2) };
            Leaf old=Exchange(ref values[1],Make(n+3));
            sum=(sum+ReadNodes(in values,3)+old.Value)&65535;
        }
        return sum;
    }
    public static int Entries(int count,int seed)
    {
        int sum=seed&65535;
        for(int i=0;i<count;i++)
        {
            int n=(seed+i*17)&65535;
            Entry[] values={ new() { Left=Make(n),Right=Make(n+1),Tag=(n+2)&65535 },
                             new() { Left=Make(n+3),Right=Make(n+4),Tag=(n+5)&65535 } };
            Leaf old=Exchange(ref values[1].Left,Make(n+6));
            sum=(sum+ReadEntries(in values,3)+old.Value)&65535;
        }
        return sum;
    }
}
