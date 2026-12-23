namespace Sharpest.Compiler.Tests;

public static class BorrowCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("in-owner", "Node n=Make(7); return Read(n)+Read(in n)+n.Value;", 21, 1);
        yield return Case("in-shared-alias", "Node n=Make(9); return ReadTwo(n,n)+n.Value;", 27, 1);
        yield return Case("in-temporary", "return Read(Make(13));", 13, 1);
        yield return Case("in-new", "return Read(new() { Value=17 });", 17, 1);
        yield return Case("in-scalar-literal", "return ReadInt(23);", 23, 0);
        yield return Case("in-scalar-expression", "int x=3; return ReadInt(x+5)+x;", 11, 0);
        yield return Case("in-struct-temporary", "return ReadPoint(new() { X=3,Y=4 });", 7, 0);
        yield return Case("in-partial-struct-field", "Point p; p.X=7; return ReadInt(in p.X);", 7, 0);
        yield return Case("in-temporary-field", "return ReadInt(in Make(9).Value);", 9, 1);
        yield return Case("ref-scalar", "int x=2; AddThree(ref x); return x;", 5, 0);
        yield return Case("ref-bool", "bool value=true; Clear(ref value); return value ? 1 : 0;", 0, 0);
        yield return Case("ref-struct", "Point p=new() { X=2,Y=3 }; ChangePoint(ref p); return p.X+p.Y;", 12, 0);
        yield return Case("ref-disjoint-struct", "Point p=new() { X=2,Y=3 }; Two(ref p.X,ref p.Y); return p.X*10+p.Y;", 46, 0);
        yield return Case("ref-disjoint-object", "Node n=Make(2); n.Point.X=3; Two(ref n.Value,ref n.Point.X); return n.Value*10+n.Point.X;", 46, 1);
        yield return Case("in-ref-disjoint", "Point p=new() { X=2,Y=3 }; int r=ReadAndChange(in p.X,ref p.Y); return r*10+p.Y;", 26, 0);
        yield return Case("in-field-later-write", "Point p=new() { X=2 }; return WithValue(in p.X,p.Y=5)+p.Y;", 12, 0);
        yield return Case("ref-owner-payload", "Node n=Make(7); Bump(ref n); return n.Value;", 8, 1);
        yield return Case("ref-owner-replace", "Node n=Make(7); Replace(ref n,19); return n.Value;", 19, 2);
        yield return Case("ref-owner-self", "Node n=Make(11); Self(ref n); return n.Value;", 11, 1);
        yield return Case("ref-owner-extract", "Node n=Make(7); Node old=Extract(ref n); return old.Value*10+n.Value;", 78, 2);
        yield return Case("ref-reborrow", "Node n=Make(13); int before=Reborrow(ref n); return before+n.Value;", 27, 1);
        yield return Case("in-reborrow", "Node n=Make(7); return Forward(n)+n.Value;", 14, 1);
        yield return Case("ref-recursion", "int x=1; Recur(ref x,5); return x;", 16, 0);
        yield return Case("value-before-ref", "int x=2; int r=Snapshot(x,ref x); return r*10+x;", 75, 0);
        yield return Case("in-after-ref-call", "int x=2; AddThree(ref x); return ReadInt(in x);", 5, 0);
        yield return Case("ref-range-invalidation", "int x=1; if(x>=0) { Negative(ref x); return x%31; } return 0;", -17, 0);
        yield return Case("ref-range-snapshot", "int x=1; int old=x; Negative(ref x); return old%31+x%31;", -16, 0);
        yield return Case("ref-conditional-restore", "Node n=Make(5); Restore(ref n,true); return n.Value;", 7, 2);
        yield return Case("ref-loop-restore", "Node n=Make(1); for(int i=0;i<4;i++) { int next=n.Value+1; Replace(ref n,next); } return n.Value;", 5, 5);
        yield return Case("ref-loop", "Node n=Make(1); for(int i=0;i<4;i++) Bump(ref n); return n.Value;", 5, 1);
        yield return Case("in-lifetime-consume-after", "Node n=Make(7); int a=Read(n); return a+Take(n);", 14, 1);
        yield return Case("ref-temporary-field", "int i=0; AddThree(ref Make(++i).Value); return i;", 1, 1);
        yield return Case("ref-nested-struct-field", "Node n=Make(3); ChangePoint(ref n.Point); return n.Point.X+n.Point.Y+n.Value;", 10, 1);
        yield return Case("ref-copy-partial-field", "Point p; p.X=2; AddThree(ref p.X); return p.X;", 5, 0);
    }

    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[]
    {
        new object[] { c[0], c[1], c[2], c[3], false },
        new object[] { c[0], c[1], c[2], c[3], true }
    });

    public static string Source(string body, string extra = "") => """
        struct Point { public int X; public int Y; }
        class Node { public int Value; public bool Flag; public Point Point; }
        static class Program
        {
            static Node Make(int value) => new() { Value=value };
            static int Take(Node n) => n.Value;
            static int Read(in Node n) => n.Value;
            static int ReadTwo(in Node a,in Node b) => a.Value+b.Value;
            static int ReadInt(in int value) => value;
            static int ReadPoint(in Point value) => value.X+value.Y;
            static int WithValue(in int value,int other) => value+other;
            static void AddThree(ref int value) { value+=3; }
            static void Clear(ref bool value) { value=false; }
            static void Negative(ref int value) { value=-17; }
            static void ChangePoint(ref Point value) { value.X+=3; value.Y+=4; }
            static void Two(ref int first,ref int second) { first+=2; second+=3; }
            static int ReadAndChange(in int first,ref int second) { second+=3; return first; }
            static void Bump(ref Node n) { n.Value++; }
            static void Replace(ref Node n,int value) { n=Make(value); }
            static void Self(ref Node n) { n=n; }
            static Node Extract(ref Node n) { Node old=n; n=Make(old.Value+1); return old; }
            static int Reborrow(ref Node n) { int old=Read(n); Bump(ref n); return old; }
            static int Forward(in Node n) => Read(n);
            static void Recur(ref int value,int depth) { if(depth==0) return; AddThree(ref value); Recur(ref value,depth-1); }
            static int Snapshot(int value,ref int location) { location+=3; return value+location; }
            static void Restore(ref Node n,bool flag) { Node old=n; if(flag) n=Make(old.Value+2); else n=Make(old.Value+3); }
        """ + extra + " public static int Main() {" + body + "} }";

    private static object[] Case(string name,string body,int expected,int allocations) =>
        [name,Source(body),expected,allocations];
}
