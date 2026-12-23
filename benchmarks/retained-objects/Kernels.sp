namespace Sharpest.RetainedObjects;

public struct Leaf { public int A; public int B; public int C; public int D; }
public struct Block { public Leaf A; public Leaf B; public Leaf C; public Leaf D; }
public struct Page { public Block A; public Block B; public Block C; public Block D; }
public struct Buffer { public Page A; public Page B; public Page C; public Page D; }
public class Node { public int Mark; public Buffer Data; }

public static class Kernels
{
    private static Node Make(int mark,int tag)
    {
        Node value=new() { Mark=mark&65535 };
        value.Data.A.A.A.A=(mark^tag)&65535;
        value.Data.D.D.D.D=(mark+tag)&65535;
        return value;
    }

    private static int Burn(in Node value,int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
            checksum=((checksum*17+value.Mark+i)^value.Data.D.D.D.D)&65535;
        return checksum;
    }

    private static int Walk(in Node parent,int depth,int rounds,int seed)
    {
        Node current=Make(seed+parent.Mark,depth);
        int child;
        if(depth<=0) child=Burn(current,rounds,seed);
        else child=Walk(current,depth-1,rounds,seed+3);
        return (child+parent.Data.A.A.A.A*3+current.Data.D.D.D.D)&65535;
    }

    public static int Retained(int depth,int rounds,int seed)
    {
        Node root=Make(seed,7);
        return Walk(root,depth,rounds,seed);
    }

    public static int Empty(int depth,int rounds,int seed) => seed&65535;
}
