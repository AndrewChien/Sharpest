namespace Sharpest.Compiler.Tests;

public static class RecursiveOwnerCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("nested-inline", "Node n=new() { Child=new() { Value=5 } }; return n.Child.Value;", 5, 2);
        yield return Case("child-move", "Leaf child=MakeLeaf(7); Node n=new() { Child=child }; return n.Child.Value+n.Tag;", 7, 2);
        yield return Case("return-parent", "Node n=Make(7); return n.Child.Value+n.Tag;", 24, 2);
        yield return Case("conditional-parent", "Node n=Test() ? Make(3) : Make(9); return n.Child.Value;", 3, 2);
        yield return Case("conditional-child", "Node n=new() { Child=Test() ? MakeLeaf(3) : MakeLeaf(9) }; return n.Child.Value;", 3, 2);
        yield return Case("multiple-children", "Branch b=new() { Right=MakeLeaf(3), Left=Make(5), Tag=9 }; return b.Left.Child.Value+b.Right.Value+b.Tag;", 17, 4);
        yield return Case("discard-parent", "new Branch() { Right=MakeLeaf(3), Left=Make(5) }; return 0;", 0, 4);
        yield return Case("temporary-parent", "return Make(8).Child.Value;", 8, 2);
        yield return Case("parent-move", "Node a=Make(5); Node b=Pass(a); return b.Child.Value;", 5, 2);
        yield return Case("replace-child", "Node n=Make(5); n.Child=MakeLeaf(n.Child.Value+2); return n.Child.Value;", 7, 3);
        yield return Case("replace-child-from-local", "Leaf next=MakeLeaf(9); Node n=Make(5); n.Child=next; return n.Child.Value;", 9, 3);
        yield return Case("replace-parent", "Node n=Make(5); n=Make(9); return n.Child.Value;", 9, 4);
        yield return Case("replace-nested-parent", "Branch b=new() { Left=Make(5), Right=MakeLeaf(3) }; b.Left=Make(b.Left.Child.Value+2); return b.Left.Child.Value;", 7, 6);
        yield return Case("replace-nested-child", "Branch b=new() { Left=Make(5), Right=MakeLeaf(3) }; b.Left.Child=MakeLeaf(9); return b.Left.Child.Value;", 9, 5);
        yield return Case("replace-child-loop", "Node n=Make(0); for(int i=0;i<3;i++) n.Child=MakeLeaf(n.Child.Value+1); return n.Child.Value;", 3, 5);
        yield return Case("loop-jumps", "int sum=0; for(int i=0;i<4;i++) { Node n=Make(i); if(i==1) continue; if(i==3) break; sum+=n.Child.Value; } return sum;", 2, 8);
        yield return Case("in-child", "Node n=Make(6); return Read(in n.Child)+Read((n.Child));", 12, 2);
        yield return Case("ref-child", "Node n=Make(6); Change(ref n.Child,9); return n.Child.Value;", 9, 3);
        yield return Case("ref-payload", "Node n=Make(6); Bump(ref n.Child.Value); return n.Child.Value;", 7, 2);
        yield return Case("in-parent", "Node n=Make(8); return ReadNode(in n);", 8, 2);
        yield return Case("ref-child-return-old", "Node n=Make(4); Leaf old=Swap(ref n.Child,9); return old.Value+n.Child.Value;", 13, 3);
        yield return Case("ref-disjoint-children", "Branch b=new() { Left=Make(5), Right=MakeLeaf(3) }; ChangeTwo(ref b.Left.Child,ref b.Right); return b.Left.Child.Value+b.Right.Value;", 17, 6);
        yield return Case("scope-return", "Node a=Make(1); { Node b=Make(2); return a.Child.Value+b.Child.Value; }", 3, 4);
        yield return Case("argument-parents", "return Both(Make(3),Make(4));", 7, 4);
        yield return Case("initializer-order", "int i=0; Branch b=new() { Right=new() { Value=++i }, Left=new() { Tag=++i, Child=new() { Value=++i } }, Tag=++i }; return b.Right.Value*1000+b.Left.Tag*100+b.Left.Child.Value*10+b.Tag;", 1234, 4);
        yield return Case("replace-borrow-old", "Node n=Make(7); n.Child=Copy(in n.Child); return (n.Child).Value;", 8, 3);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];

    public static string Source(string body) => """
        class Leaf { public int Value; }
        class Node { public Leaf Child; public int Tag; }
        class Branch { public Node Left; public Leaf Right; public int Tag; }
        public static class Program
        {
            static Leaf MakeLeaf(int value) => new() { Value=value };
            static Node Make(int value) => new() { Child=MakeLeaf(value), Tag=value+10 };
            static Node Pass(Node n) => n;
            static bool Test() => true;
            static int Both(Node a,Node b) => a.Child.Value+b.Child.Value;
            static int Read(in Leaf leaf) => leaf.Value;
            static int ReadNode(in Node n) => Read(in n.Child);
            static void Bump(ref int value) { value++; }
            static void Change(ref Leaf leaf,int next) { leaf=MakeLeaf(next); }
            static Leaf Copy(in Leaf leaf) => MakeLeaf(leaf.Value+1);
            static Leaf Swap(ref Leaf leaf,int next)
            {
                Leaf old=leaf;
                leaf=MakeLeaf(next);
                return old;
            }
            static void ChangeTwo(ref Leaf a,ref Leaf b) { a=MakeLeaf(8); b=MakeLeaf(9); }
            public static int Main()
            {
        """ + body + "\n} }";
}
