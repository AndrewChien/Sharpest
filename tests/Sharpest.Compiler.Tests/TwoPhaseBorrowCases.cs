namespace Sharpest.Compiler.Tests;

public static class TwoPhaseBorrowCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("staged-scalar", "int x=2; Set(ref x,x+3); return x;", 5, 0);
        yield return Case("staged-scalar-self", "int x=2; return Set(ref x,x);", 2, 0);
        yield return Case("staged-bool", "bool b=true; SetBool(ref b,!b); return b ? 1 : 0;", 0, 0);
        yield return Case("staged-copy-struct", "Point p=new() { X=2,Y=3 }; SetPoint(ref p,p.X+p.Y); return p.X*10+p.Y;", 56, 0);
        yield return Case("staged-partial-copy", "Point p; p.X=2; Set(ref p.X,p.X+1); return p.X;", 3, 0);
        yield return Case("staged-class", "Node n=Make(1); Replace(ref n,n.Value+1); return n.Value;", 2, 2);
        yield return Case("staged-class-in", "Node n=Make(2); Replace(ref n,Read(in n)+1); return n.Value;", 3, 2);
        yield return Case("staged-class-implicit-in", "Node n=Make(2); Replace(ref n,Read(n)+Read(n)); return n.Value;", 4, 2);
        yield return Case("staged-class-field", "Node n=Make(2); Set(ref n.Value,n.Value+1); return n.Value;", 3, 1);
        yield return Case("staged-field-parent-read", "Node n=Make(2); Set(ref n.Value,Read(in n)+1); return n.Value;", 3, 1);
        yield return Case("staged-field-parent-copy", "Point p=new() { X=2,Y=3 }; Set(ref p.X,ReadPoint(in p)); return p.X*10+p.Y;", 53, 0);
        yield return Case("staged-owned-struct", "Owner o=MakeOwner(2); ReplaceOwner(ref o,o.Child.Value+o.Tag); return o.Child.Value;", 14, 2);
        yield return Case("staged-owned-struct-in", "Owner o=MakeOwner(2); ReplaceOwner(ref o,ReadOwner(in o)+ReadLeaf(in o.Child)); return o.Child.Value;", 4, 2);
        yield return Case("staged-owned-field", "Owner o=MakeOwner(2); ReplaceLeaf(ref o.Child,o.Child.Value+1); return o.Child.Value+o.Tag;", 15, 2);
        yield return Case("staged-deep-owned-field", "Container c=MakeContainer(2); ReplaceLeaf(ref c.Value.Child,ReadOwner(in c.Value)+c.Tag); return c.Value.Child.Value;", 5, 3);
        yield return Case("staged-deep-owned-struct", "Container c=MakeContainer(2); ReplaceOwner(ref c.Value,c.Value.Child.Value+c.Tag); return c.Value.Child.Value;", 5, 3);
        yield return Case("staged-disjoint-write", "Point p=new() { X=2,Y=3 }; Set(ref p.X,p.Y=7); return p.X*10+p.Y;", 77, 0);
        yield return Case("staged-disjoint-move", "Owner o=MakeOwner(3); Set(ref o.Tag,TakeLeaf(o.Child)); return o.Tag;", 3, 1);
        yield return Case("staged-disjoint-refs", "Point p=new() { X=2,Y=3 }; int order=0; int r=SetTwo(ref p.X,ref p.Y,++order+p.X+p.Y); return r+order*100;", 167, 0);
        yield return Case("staged-later-ref-snapshot", "Point p=new() { X=2,Y=3 }; int r=Snapshots(ref p.X,p.Y,ref p.Y,p.X); return r+p.X+p.Y;", 37, 0);
        yield return Case("staged-conditional", "int x=2; Set(ref x,x>0 ? x+1 : x-1); return x;", 3, 0);
        yield return Case("staged-conditional-in", "Node n=Make(2); Replace(ref n,n.Value>0 ? Read(n)+1 : Read(n)-1); return n.Value;", 3, 2);
        yield return Case("staged-short-circuit", "bool b=true; SetBool(ref b,b && ReadInt(1)>0); return b ? 7 : 0;", 7, 0);
        yield return Case("staged-short-circuit-skipped", "bool b=false; int i=0; SetBool(ref b,b && ++i>0); return i;", 0, 0);
        yield return Case("staged-loop", "Node n=Make(1); for(int i=0;i<4;i++) Replace(ref n,Read(n)+1); return n.Value;", 5, 5);
        yield return Case("staged-reborrow", "Node n=Make(2); IncrementFromSnapshot(ref n); return n.Value;", 3, 2);
        yield return Case("staged-recursion", "int x=2; RecurSnapshot(ref x,3); return x;", 16, 0);
        yield return Case("staged-temporary-location-once", "int i=0; Set(ref Make(++i).Value,++i); return i;", 2, 1);
        yield return Case("staged-later-in-temporary", "Node n=Make(2); Replace(ref n,Read(Make(n.Value+1))); return n.Value;", 3, 3);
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
        struct Owner { public Leaf Child; public int Tag; }
        class Container { public Owner Value; public int Tag; }
        """ + BorrowCases.Source(body, """
        static Leaf MakeLeaf(int value) => new() { Value=value };
        static Owner MakeOwner(int value) => new() { Child=MakeLeaf(value),Tag=value+10 };
        static Container MakeContainer(int value) => new() { Value=MakeOwner(value),Tag=3 };
        static int ReadOwner(in Owner o) => o.Child.Value;
        static int ReadLeaf(in Leaf leaf) => leaf.Value;
        static int TakeLeaf(Leaf leaf) => leaf.Value;
        static int Set(ref int target,int value) { target=value; return target; }
        static void SetBool(ref bool target,bool value) { target=value; }
        static void SetPoint(ref Point target,int value) { target.X=value; target.Y=value+1; }
        static int SetTwo(ref int first,ref int second,int value) { first=value; second=value+1; return first*10+second; }
        static int Snapshots(ref int first,int snapshot,ref int second,int next) { first=snapshot; second=next; return first*10+second; }
        static void ReplaceOwner(ref Owner target,int value) { target=MakeOwner(value); }
        static void ReplaceLeaf(ref Leaf target,int value) { target=MakeLeaf(value); }
        static void IncrementFromSnapshot(ref Node n) { Replace(ref n,Read(n)+1); }
        static void RecurSnapshot(ref int x,int depth) { if(depth==0) return; Set(ref x,x+x); RecurSnapshot(ref x,depth-1); }
        static int Overlap(ref int target,in int other) => other;
        static void PointAndField(ref Point first,ref int second) { second=first.X; }
        """);
}
