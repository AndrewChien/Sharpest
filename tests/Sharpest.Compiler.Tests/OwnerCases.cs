namespace Sharpest.Compiler.Tests;

public static class OwnerCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("default-fields", "Node n=new(); return n.Flag ? 1 : n.Value+n.Point.X+n.Point.Y;", 0, 1);
        yield return Case("initializer", "Node n=new() { Value=42, Flag=true }; return n.Flag ? n.Value : 0;", 42, 1);
        yield return Case("nested-copy", "Node n=new() { Point=new() { X=4, Y=5 } }; return n.Point.X+n.Point.Y;", 9, 1);
        yield return Case("field-update", "Node n=new() { Value=3 }; n.Value+=4; n.Value++; n.Point.X=7; return n.Value+n.Point.X;", 15, 1);
        yield return Case("copy-payload", "Node n=new() { Point=new() { X=5 } }; Point p=n.Point; p.X=10; return n.Point.X+p.X;", 15, 1);
        yield return Case("move", "Node a=Make(11); Node b=a; return b.Value;", 11, 1);
        yield return Case("self-move", "Node n=Make(17); n=n; return n.Value;", 17, 1);
        yield return Case("overwrite", "Node n=Make(4); n=Make(8); return n.Value;", 8, 2);
        yield return Case("move-overwrite", "Node a=Make(13); Node b=Make(1); b=a; return b.Value;", 13, 2);
        yield return Case("consume", "Node n=Make(19); return Take(n);", 19, 1);
        yield return Case("return-move", "Node n=Make(21); n=Pass(n); return n.Value;", 21, 1);
        yield return Case("call-chain", "return Take(Pass(Make(27)));", 27, 1);
        yield return Case("branch-drop", "Node n=Make(5); if(Test()) { Node moved=n; } return 3;", 3, 1);
        yield return Case("branch-reinitialize", "Node n=Make(5); if(Test()) { Node moved=n; } n=Make(7); return n.Value;", 7, 2);
        yield return Case("conditional-true", "Node n=Test() ? Make(31) : Make(43); return n.Value;", 31, 1);
        yield return Case("conditional-false", "Node n=!Test() ? Make(31) : Make(43); return n.Value;", 43, 1);
        yield return Case("conditional-move", "Node a=Make(2); Node b=Make(3); Node n=Test() ? a : b; return n.Value;", 2, 2);
        yield return Case("assignment-result", "Node a=Make(1); Node b=(a=Make(7)); return b.Value;", 7, 2);
        yield return Case("assignment-chain", "Node a=new(); Node b=new(); a=b=Make(23); return a.Value;", 23, 3);
        yield return Case("argument-snapshots", "Node a=Make(1); return Both(a=Make(11), a=Make(13));", 24, 3);
        yield return Case("new-discard", "new Node(); return 0;", 0, 1);
        yield return Case("return-discard", "Make(13); return 0;", 0, 1);
        yield return Case("temporary-fields", "return Make(9).Value+Make(11).Value;", 20, 2);
        yield return Case("short-circuit", "bool f=false && Make(5).Value==5; return f ? 1 : 0;", 0, 0);
        yield return Case("conditional-field", "return (Test() ? Make(29) : Make(41)).Value;", 29, 1);
        yield return Case("initializer-order", "int i=0; Node n=new() { Value=++i, Point=new() { X=++i, Y=++i } }; return n.Value*100+n.Point.X*10+n.Point.Y;", 123, 1);
        yield return Case("loop-cleanup", "int sum=0; for(int i=0;i<4;i++) { Node n=Make(i); if(i==1) continue; if(i==3) break; sum+=n.Value; } return sum;", 2, 4);
        yield return Case("loop-owner-header", "int sum=0; for(Node n=Make(2); n.Value<6; n.Value++) { if(n.Value==3) continue; if(n.Value==5) break; sum+=n.Value; } return sum;", 6, 1);
        yield return Case("nested-return", "Node a=Make(1); { Node b=Make(2); if(Test()) return a.Value+b.Value; } return 0;", 3, 2);
        yield return Case("loop-reinitialize", "Node n=Make(1); for(int i=0;i<3;i++) { Node moved=n; n=Make(moved.Value+1); } return n.Value;", 4, 4);
        yield return Case("empty-object", "Empty a=new(); Empty b=a; return 0;", 0, 1);
        yield return Case("recursive-return", "Node n=Recur(Make(7), 4); return n.Value;", 11, 1);
        yield return Case("condition-temporary", "int i=0; while(Make(i).Value<3) i++; return i;", 3, 4);
        yield return Case("nested-argument-lifetime", "return Both(Make(7), Pass(Make(13)));", 20, 2);
        yield return Case("assignment-receiver", "Node a=Make(1); int x=(a=Make(5)).Value; return a.Value+x;", 10, 2);
        yield return Case("conditional-assignment-receiver", "Node a=Make(1); int x=Test() ? (a=Make(5)).Value : 2; return a.Value+x;", 10, 2);
    }

    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[]
    {
        new object[] { c[0], c[1], c[2], c[3], false },
        new object[] { c[0], c[1], c[2], c[3], true }
    });

    public static string Source(string body) => """
        struct Point { public int X; public int Y; }
        class Node { public int Value; public bool Flag; public Point Point; }
        class Empty {}
        static class Program
        {
            static Node Make(int value) => new() { Value=value };
            static int Take(Node n) => n.Value;
            static Node Pass(Node n) => n;
            static int Both(Node a, Node b) => a.Value+b.Value;
            static bool Test() => true;
            static Node Recur(Node n, int depth)
            {
                if(depth==0) return n;
                n.Value++;
                return Recur(n, depth-1);
            }
            public static int Main()
            {
        """ + body + "} }";

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];
}
