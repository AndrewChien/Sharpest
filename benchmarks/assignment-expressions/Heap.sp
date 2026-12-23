namespace Sharpest.AssignmentExpressions;

class Leaf { public int Value; }
struct Owner { public Leaf Child; public int Tag; }
struct Bundle { public Owner Left; public Leaf Right; public int Tag; }
class Holder { public Bundle Value; public int Tag; }

public static class Kernels
{
    static Leaf MakeLeaf(int value) => new() { Value=value };
    static Owner Make(int value) => new() { Child=MakeLeaf(value), Tag=value+10 };
    static Holder MakeHolder(int value) => new()
    {
        Value=new() { Left=Make(value), Right=MakeLeaf(value+1), Tag=value+2 }, Tag=3
    };

    public static int HeapEmbedded(int seed)
    {
        Holder holder=MakeHolder(seed);
        Owner result=(holder.Value.Left=Make(seed+7));
        return result.Child.Value+holder.Value.Right.Value;
    }
}
