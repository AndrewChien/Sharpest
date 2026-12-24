public class Node { public int Value; }
public struct Owner { public Node Child; public int Tag; }

public static class Program
{
    static ref Node Child(ref Owner owner) => ref owner.Child;
    static ref Node Forward(ref Owner owner) => ref Child(ref owner);
    static ref readonly Node Frozen(in Node node) => ref node;
    static ref int CountAndBorrow(ref int count,ref int target) { count++; return ref target; }
    static ref int Recurse(ref int value,int depth)
    {
        if(depth<=0) return ref value;
        return ref Recurse(ref value,depth-1);
    }

    public static int Main()
    {
        Owner owner=new() { Child=new() { Value=1 },Tag=3 };
        ref Node child=ref Forward(ref owner);
        owner.Tag=8;
        child=new() { Value=7 };
        ref readonly Node frozen=ref Frozen(in child);
        int snapshot=frozen.Value;
        ref int value=ref Recurse(ref child.Value,3);
        value+=owner.Tag;
        int count=0;
        ref int counted=ref CountAndBorrow(ref count,ref owner.Tag);
        count++;
        counted+=count;
        return snapshot+owner.Child.Value+owner.Tag-32;
    }
}
