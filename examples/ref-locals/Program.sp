class Node { public int Value; }
struct Owner { public Node Child; public int Tag; }
static class Program
{
    static int Read(in Node node) => node.Value;
    static int Main()
    {
        Owner owner=new() { Child=new() { Value=1 },Tag=10 };
        ref Owner alias=ref owner;
        ref Node child=ref alias.Child;
        child=new() { Value=7 };
        ref readonly Node frozen=ref child;
        int value=Read(in frozen);
        alias.Tag+=value;
        return owner.Child.Value+owner.Tag==24 ? 0 : 1;
    }
}
