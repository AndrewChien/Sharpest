namespace Sharpest.Compiler.Tests;

public static class BorrowReturnCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("ret-int", "int n=1; ref int r=ref GetInt(ref n); r=7; return n;", 7, 0);
        yield return Case("ret-bool", "bool b=false; ref bool r=ref GetBool(ref b); r=true; return b ? 7 : 0;", 7, 0);
        yield return Case("ret-inferred", "int n=1; ref var r=ref GetInt(ref n); r+=6; return n;", 7, 0);
        yield return Case("ret-lhs", "int n=1; GetInt(ref n)=7; return n;", 7, 0);
        yield return Case("ret-postfix", "int n=1; int x=GetInt(ref n)++; return x*10+n;", 12, 0);
        yield return Case("ret-prefix", "int n=1; int x=++GetInt(ref n); return x*10+n;", 22, 0);
        yield return Case("ret-snapshot", "int n=7; int x=GetFrozenInt(in n); n=8; return x*10+n;", 78, 0);
        yield return Case("ret-shared", "int n=7; ref readonly int a=ref GetFrozenInt(in n); ref readonly int b=ref GetFrozenInt(in n); return a+b;", 14, 0);
        yield return Case("ret-nested-call", "int n=1; ref int r=ref GetInt(ref GetInt(ref n)); r=7; return n;", 7, 0);
        yield return Case("ret-local-reborrow", "int n=1; ref int a=ref n; ref int r=ref GetInt(ref a); r=7; a++; return n;", 8, 0);
        yield return Case("ret-reborrow-result", "int n=1; ref int r=ref GetInt(ref n); ref int s=ref r; s=7; r++; return n;", 8, 0);
        yield return Case("ret-copy-root", "Coord c=new(); GetCoord(ref c)=new() { X=7,Y=8 }; return c.X+c.Y;", 15, 0);
        yield return Case("ret-copy-field", "Coord c=new(); ref int r=ref GetX(ref c); c.Y=8; r=7; return c.X+c.Y;", 15, 0);
        yield return Case("ret-readonly-copy", "Coord c=new() { X=7,Y=8 }; ref readonly Coord r=ref GetFrozenCoord(in c); return r.X+r.Y;", 15, 0);
        yield return Case("ret-branch-path", "Coord c=new() { X=7 }; ref int r=ref SamePath(ref c,true); r++; return c.X;", 8, 0);
        yield return Case("ret-recursive", "Coord c=new() { X=1 }; ref int r=ref RecurseX(ref c,3); r=7; return c.X;", 7, 0);
        yield return Case("ret-mutual", "int n=1; ref int r=ref MutualA(ref n,4); r=7; return n;", 7, 0);
        yield return Case("ret-once", "int n=1; IncrementRef(ref n,2)=7; return n;", 7, 0);
        yield return Case("ret-once-snapshot", "int n=1; int x=IncrementRef(ref n,2); return x+n;", 6, 0);
        yield return Case("ret-once-compound", "int n=1; IncrementRef(ref n,2)+=1; return n;", 4, 0);
        yield return Case("ret-once-postfix", "int n=1; int x=IncrementRef(ref n,2)++; return x*10+n;", 34, 0);
        yield return Case("ret-once-compound-expression", "int n=1; int x=(IncrementRef(ref n,2)+=1); return x+n;", 8, 0);
        yield return Case("ret-other-owned-argument", "int n=1; ref int r=ref WithTemporary(ref n,MakeNode(8)); r=7; return n;", 7, 1);
        yield return Case("ret-node-root", "Node n=MakeNode(1); ref Node r=ref GetNode(ref n); r=MakeNode(7); return n.Value;", 7, 2);
        yield return Case("ret-node-move", "Node n=MakeNode(7); Node p=GetNode(ref n); return p.Value;", 7, 1);
        yield return Case("ret-node-restore", "Node n=MakeNode(7); ref Node r=ref GetNode(ref n); Node p=r; r=MakeNode(8); return n.Value+p.Value;", 15, 2);
        yield return Case("ret-node-self", "Node n=MakeNode(7); ref Node r=ref GetNode(ref n); r=r; return n.Value;", 7, 1);
        yield return Case("ret-node-discard", "Node n=MakeNode(7); GetNode(ref n); return n.Value;", 7, 1);
        yield return Case("ret-node-field", "Node n=MakeNode(1); GetNode(ref n).Value=7; return n.Value;", 7, 1);
        yield return Case("ret-readonly-node-root", "Node n=MakeNode(7); ref readonly Node r=ref GetFrozenNode(in n); return r.Value;", 7, 1);
        yield return Case("ret-readonly-node-forward", "Node n=MakeNode(7); ref readonly Node r=ref ForwardFrozen(in n); return r.Value;", 7, 1);
        yield return Case("ret-readonly-node-after-calls", "Node n=MakeNode(7); ref readonly Node r=ref ForwardFrozen(in n); int x=ValueLocal(8); MakeNode(9); return r.Value+x;", 16, 2);
        yield return Case("ret-int-after-calls", "int n=1; ref int r=ref GetInt(ref n); int x=ValueLocal(8); SetInt(ref r,7); return n+x;", 16, 0);
        yield return Case("ret-readonly-node-payload", "Node n=MakeNode(7); ref readonly int r=ref GetFrozenValue(in n); return r;", 7, 1);
        yield return Case("ret-owner-root", "Owner o=MakeOwner(1); GetOwner(ref o)=MakeOwner(7); return o.Child.Value+o.Tag;", 24, 2);
        yield return Case("ret-owner-child", "Owner o=MakeOwner(1); ref Node r=ref GetChild(ref o); o.Tag=8; r=MakeNode(7); return o.Child.Value+o.Tag;", 15, 2);
        yield return Case("ret-owner-move-field", "Owner o=MakeOwner(1); Node p=GetChild(ref o); o.Child=MakeNode(7); return p.Value+o.Child.Value;", 8, 2);
        yield return Case("ret-owner-forward", "Owner o=MakeOwner(1); ref Node r=ref ForwardChild(ref o); r=MakeNode(7); return o.Child.Value;", 7, 2);
        yield return Case("ret-owner-local-path", "Owner o=MakeOwner(1); ref Node r=ref ChildFromAlias(ref o); r=MakeNode(7); return o.Child.Value;", 7, 2);
        yield return Case("ret-nested-owner-call", "Owner o=MakeOwner(1); ref Node r=ref GetChild(ref GetOwner(ref o)); r=MakeNode(7); return o.Child.Value;", 7, 2);
        yield return Case("ret-box-deep", "Box b=MakeBox(1); ref Node r=ref BoxChild(ref b); b.Spare=MakeNode(8); r=MakeNode(7); return b.Value.Child.Value+b.Spare.Value;", 15, 5);
        yield return Case("ret-box-field", "Box b=MakeBox(1); BoxChild(ref b).Value=7; return b.Value.Child.Value;", 7, 3);
        yield return Case("ret-box-readonly", "Box b=MakeBox(1); ref readonly Node r=ref FrozenBoxChild(in b); return r.Value;", 1, 3);
        yield return Case("ret-call-after-replace", "Node n=MakeNode(1); ref Node r=ref ReplaceAndRef(ref n,7); return r.Value;", 7, 2);
        yield return Case("ret-call-ref-restore", "Node n=MakeNode(7); ref Node r=ref TakeAndRestore(ref n); return r.Value;", 8, 2);
        yield return Case("ret-assignment-result", "Node n=MakeNode(1); Node p=(GetNode(ref n)=MakeNode(7)); return p.Value;", 7, 2);
        yield return Case("ret-loop", "int n=1; for(int i=0;i<3;i++) { ref int r=ref GetInt(ref n); r+=i; } return n;", 4, 0);
        yield return Case("ret-loop-exits", "int n=0; for(int i=0;i<5;i++) { ref int r=ref GetInt(ref n); r++; if(i==1) continue; if(i==3) break; r++; } return n;", 6, 0);
        yield return Case("ret-loop-owned-temporary", "int n=1; for(int i=0;i<2;i++) { ref int r=ref WithTemporary(ref n,MakeNode(i)); r+=i; } return n;", 2, 2);
        yield return Case("ret-expired-path", "Box b=MakeBox(1); ref Node r=ref BoxChild(ref b); int x=r.Value; Box old=b; MakeNode(8); return x+old.Value.Child.Value;", 2, 4);
        yield return Case("ret-in-argument", "int n=7; return ReadInt(in GetFrozenInt(in n));", 7, 0);
        yield return Case("ret-ref-argument", "int n=1; SetInt(ref GetInt(ref n),7); return n;", 7, 0);
        yield return Case("ret-extra-ref-second", "int a=1; int b=2; ref int r=ref Second(ref a,ref b); a=4; r+=5; return a+b;", 11, 0);
        yield return Case("ret-extra-ref-first", "int a=1; int b=2; ref int r=ref First(ref a,ref b); b=4; r+=5; return a+b;", 10, 0);
        yield return Case("ret-extra-ref-fields", "Coord c=new() { X=1,Y=2 }; ref int r=ref Second(ref c.Y,ref c.X); c.Y=4; r+=5; return c.X+c.Y;", 10, 0);
        yield return Case("ret-extra-shared-same", "int n=7; ref readonly int r=ref ReadSecond(in n,in n); return r+n;", 14, 0);
        yield return Case("ret-extra-input-temporary", "int n=7; ref readonly int r=ref FrozenSecond(MakeNode(1),in n); return r;", 7, 1);
        yield return Case("ret-extra-class-handle", "Node a=MakeNode(1); Node b=MakeNode(7); ref readonly Node r=ref FrozenNodeSecond(in a,in b); a=MakeNode(2); return r.Value+a.Value;", 9, 3);
        yield return Case("ret-extra-class-field", "Node a=MakeNode(1); Node b=MakeNode(7); ref readonly int r=ref FrozenFieldSecond(in a,in b); a=MakeNode(2); return r+a.Value;", 9, 3);
        yield return Case("ret-extra-owned-replace", "Node a=MakeNode(1); Node b=MakeNode(2); ref Node r=ref NodeSecond(ref a,ref b); a=MakeNode(4); r=MakeNode(7); return a.Value+b.Value;", 11, 4);
        yield return Case("ret-extra-owned-restore", "Node a=MakeNode(1); Node b=MakeNode(2); ref Node r=ref RestoredSecond(ref a,ref b); r=MakeNode(7); return a.Value+b.Value;", 15, 4);
        yield return Case("ret-extra-mutual-swap", "int a=1; int b=2; ref int r=ref MultiA(ref a,ref b,4); a=5; r=7; return a+b;", 12, 0);
        yield return Case("ret-extra-loop", "int a=0; int b=0; for(int i=0;i<4;i++) { ref int r=ref Second(ref a,ref b); a+=i; r+=i; if(i==2) continue; r++; } return a+b;", 19, 0);
        yield return Case("ret-extra-branch", "int a=1; int b=2; ref int r=ref BranchSecond(ref a,ref b,true); a=4; r=7; return a+b;", 11, 0);
        yield return Case("ret-extra-branch-call", "int a=1; int b=2; ref int r=ref BranchSecond(ref a,ref b,false); r=7; return a+b;", 9, 0);
        yield return Case("ret-extra-nested-once", "int a=1; int b=2; int c=3; ref int r=ref Second(ref a,ref Second(ref b,ref c)); r=7; return a*100+b*10+c;", 237, 0);
        yield return Case("ret-extra-expired-source", "Node a=MakeNode(1); Node b=MakeNode(7); ref readonly Node r=ref FrozenNodeSecond(in a,in b); int x=r.Value; Node moved=b; return moved.Value+x+a.Value;", 15, 2);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) => [name, Source(body), expected, allocations];

    public static string Source(string body) => RefLocalCases.Source(body).Replace("public static int Main()", """
        static ref int GetInt(ref int n) => ref n;
        static ref bool GetBool(ref bool n) => ref n;
        static ref readonly int GetFrozenInt(in int n) => ref n;
        static ref Coord GetCoord(ref Coord c) => ref c;
        static ref readonly Coord GetFrozenCoord(in Coord c) => ref c;
        static ref int GetX(ref Coord c) => ref c.X;
        static ref int SamePath(ref Coord c,bool choose) { if(choose) return ref c.X; return ref c.X; }
        static ref int RecurseX(ref Coord c,int depth) { if(depth<=0) return ref c.X; return ref RecurseX(ref c,depth-1); }
        static ref int MutualA(ref int n,int depth) { if(depth<=0) return ref n; return ref MutualB(ref n,depth-1); }
        static ref int MutualB(ref int n,int depth) => ref MutualA(ref n,depth-1);
        static ref int IncrementRef(ref int n,int amount) { n+=amount; return ref n; }
        static ref int WithTemporary(ref int n,Node temporary) { int x=temporary.Value; return ref n; }
        static ref Node GetNode(ref Node n) => ref n;
        static ref readonly Node GetFrozenNode(in Node n) => ref n;
        static ref readonly Node ForwardFrozen(in Node n) => ref GetFrozenNode(in n);
        static ref readonly int GetFrozenValue(in Node n) => ref n.Value;
        static ref Owner GetOwner(ref Owner o) => ref o;
        static ref Node GetChild(ref Owner o) => ref o.Child;
        static ref Node ForwardChild(ref Owner o) => ref GetChild(ref o);
        static ref Node ChildFromAlias(ref Owner o) { ref Owner r=ref o; ref Node child=ref r.Child; return ref child; }
        static ref Node BoxChild(ref Box b) => ref b.Value.Child;
        static ref readonly Node FrozenBoxChild(in Box b) => ref b.Value.Child;
        static ref Node ReplaceAndRef(ref Node n,int value) { n=MakeNode(value); return ref n; }
        static ref Node TakeAndRestore(ref Node n) { Node old=n; n=MakeNode(8); return ref n; }
        static ref int First(ref int a,ref int b) { b++; return ref a; }
        static ref int Second(ref int a,ref int b) { a++; return ref b; }
        static ref readonly int ReadSecond(in int a,in int b) => ref b;
        static ref readonly int FrozenSecond(in Node a,in int b) => ref b;
        static ref readonly Node FrozenNodeSecond(in Node a,in Node b) => ref b;
        static ref readonly int FrozenFieldSecond(in Node a,in Node b) => ref b.Value;
        static ref Node NodeSecond(ref Node a,ref Node b) => ref b;
        static ref Node RestoredSecond(ref Node a,ref Node b) { Node old=a; a=MakeNode(8); return ref b; }
        static ref int MultiA(ref int a,ref int b,int n) { if(n<=0) return ref b; return ref MultiB(ref b,ref a,n-1); }
        static ref int MultiB(ref int x,ref int y,int n) => ref MultiA(ref y,ref x,n);
        static ref int BranchSecond(ref int a,ref int b,bool choose) { if(choose) return ref b; return ref Second(ref a,ref b); }
        public static int Main()
        """);
}
