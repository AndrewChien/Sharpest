namespace Sharpest.Compiler.Tests;

public static class RefLocalCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("ref-int", "int n=1; ref int r=ref n; r=7; return n;", 7, 0);
        yield return Case("ref-bool", "bool b=false; ref bool r=ref b; r=true; return b ? 7 : 0;", 7, 0);
        yield return Case("ref-var", "int n=1; ref var r=ref n; r+=6; return n;", 7, 0);
        yield return Case("ref-copy", "Coord c=new() { X=1,Y=2 }; ref Coord r=ref c; r=new() { X=7,Y=8 }; return c.X+c.Y;", 15, 0);
        yield return Case("ref-copy-field", "Coord c=new() { X=1,Y=2 }; ref int r=ref c.X; c.Y=8; r++; return c.X+c.Y;", 10, 0);
        yield return Case("ref-readonly", "int n=7; ref readonly int r=ref n; int x=r; n=8; return x+n;", 15, 0);
        yield return Case("ref-shared", "int n=7; ref readonly int a=ref n; ref readonly int b=ref n; return a+b;", 14, 0);
        yield return Case("ref-reborrow", "int n=1; ref int a=ref n; ref int b=ref a; b=7; a++; return n;", 8, 0);
        yield return Case("ref-shared-reborrow", "int n=7; ref int a=ref n; ref readonly int b=ref a; ref readonly int c=ref b; int x=b+c; a=8; return x+n;", 22, 0);
        yield return Case("ref-disjoint", "Coord c=new(); ref int a=ref c.X; ref int b=ref c.Y; a=7; b=8; return c.X+c.Y;", 15, 0);
        yield return Case("ref-loop", "int n=1; ref int r=ref n; for(int i=0;i<3;i++) r+=i; return n;", 4, 0);
        yield return Case("ref-loop-reborrow", "int n=1; ref int r=ref n; for(int i=0;i<3;i++) { ref int s=ref r; s+=i; } r++; return n;", 5, 0);
        yield return Case("ref-loop-exits", "int n=0; for(int i=0;i<5;i++) { ref int r=ref n; r++; if(i==1) continue; if(i==3) break; r++; } return n;", 6, 0);
        yield return Case("ref-branch", "int n=1; ref int r=ref n; if(Choose()) r=7; else r=8; n++; return n;", 8, 0);
        yield return Case("ref-branch-child", "int n=1; ref int r=ref n; if(Choose()) { ref int s=ref r; s=7; } else r=8; r++; return n;", 8, 0);
        yield return Case("ref-ref-parameter", "int n=1; Mutate(ref n); return n;", 7, 0);
        yield return Case("ref-in-parameter", "int n=7; return ReadInt(in n);", 7, 0);
        yield return Case("ref-value-parameter", "return ValueLocal(7);", 8, 0);
        yield return Case("ref-call", "int n=1; ref int r=ref n; SetInt(ref r,r+6); return n;", 7, 0);
        yield return Case("ref-class-field", "Node n=MakeNode(1); ref int r=ref n.Value; r=7; return n.Value;", 7, 1);
        yield return Case("ref-class-replace", "Node n=MakeNode(1); ref Node r=ref n; r=MakeNode(7); return n.Value;", 7, 2);
        yield return Case("ref-owned-replace", "Owner o=MakeOwner(1); ref Owner r=ref o; r=MakeOwner(7); return o.Child.Value+o.Tag;", 24, 2);
        yield return Case("ref-owned-field-move", "Owner o=MakeOwner(1); ref Owner r=ref o; Node n=r.Child; r.Child=MakeNode(7); return n.Value+o.Child.Value;", 8, 2);
        yield return Case("ref-owned-move", "Owner o=MakeOwner(7); ref Owner r=ref o; Owner p=r; return p.Child.Value+p.Tag;", 24, 1);
        yield return Case("ref-class-move", "Node n=MakeNode(7); ref Node r=ref n; Node p=r; return p.Value;", 7, 1);
        yield return Case("ref-class-self", "Node n=MakeNode(7); ref Node r=ref n; r=r; return n.Value;", 7, 1);
        yield return Case("ref-deep", "Box b=MakeBox(1); ref Owner r=ref b.Value; ref Node s=ref r.Child; s=MakeNode(7); r.Tag=8; return b.Value.Child.Value+b.Value.Tag+b.Spare.Value;", 17, 4);
        yield return Case("ref-class-sibling", "Box b=MakeBox(1); ref Node r=ref b.Value.Child; b.Spare=MakeNode(8); r.Value=7; return b.Value.Child.Value+b.Spare.Value;", 15, 4);
        yield return Case("ref-in-call", "Node n=MakeNode(7); ref readonly Node r=ref n; int x=ReadNode(in r); return x+n.Value;", 14, 1);
        yield return Case("ref-result", "Node n=MakeNode(1); ref Node r=ref n; Node p=(r=MakeNode(7)); return p.Value;", 7, 2);
        yield return Case("ref-chain", "Node n=MakeNode(1); ref Node r=ref n; r=r=MakeNode(7); return n.Value;", 7, 2);
        yield return Case("ref-readonly-then-move", "Node n=MakeNode(7); ref readonly Node r=ref n; int x=r.Value; Node p=n; return x+p.Value;", 14, 1);
        yield return Case("ref-return-owned", "Node n=MakeNode(7); Node p=TakeLocal(ref n); return n.Value+p.Value;", 15, 2);
        yield return Case("ref-restore", "Node n=MakeNode(7); ref Node r=ref n; Node p=r; r=MakeNode(8); return n.Value+p.Value;", 15, 2);
        yield return Case("ref-for-initializer", "int n=1; for(ref int r=ref n;r<4;r++) { } return n;", 4, 0);
        yield return Case("ref-early-return", "Box b=MakeBox(1); ref int r=ref b.Value.Child.Value; if(Choose()) return r; return 0;", 1, 3);
        yield return Case("ref-expired-source-move", "Box b=MakeBox(1); ref int r=ref b.Value.Child.Value; int x=r; Box old=b; MakeNode(8); return x+old.Value.Child.Value;", 2, 4);
        yield return Case("ref-expired-source-field", "Box b=MakeBox(1); ref int r=ref b.Value.Child.Value; int x=r; Node old=b.Value.Child; MakeNode(8); return x+old.Value;", 2, 4);
        yield return Case("ref-expired-source-replace", "Box b=MakeBox(1); ref Node r=ref b.Value.Child; int x=r.Value; b=MakeBox(8); return x+b.Value.Child.Value;", 9, 6);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) => [name, Source(body), expected, allocations];

    public static string Source(string body) => """
        struct Coord { public int X; public int Y; }
        class Node { public int Value; }
        struct Owner { public Node Child; public int Tag; }
        class Box { public Owner Value; public Node Spare; public int Tag; }
        static class Program
        {
            static Node MakeNode(int n) => new() { Value=n };
            static Owner MakeOwner(int n) => new() { Child=MakeNode(n),Tag=n+10 };
            static Box MakeBox(int n) => new() { Value=MakeOwner(n),Spare=MakeNode(n+1),Tag=n+20 };
            static bool Choose() => true;
            static int SetInt(ref int n,int value) { n=value; return n; }
            static void Mutate(ref int n) { ref int r=ref n; r=7; }
            static int ReadInt(in int n) { ref readonly int r=ref n; return r; }
            static int ValueLocal(int n) { ref int r=ref n; r++; return n; }
            static int ReadNode(in Node n) { ref readonly Node r=ref n; return r.Value; }
            static Node TakeLocal(ref Node n) { ref Node r=ref n; Node old=r; r=MakeNode(8); return old; }
            public static int Main()
            {
        """ + body + "\n} }";
}
