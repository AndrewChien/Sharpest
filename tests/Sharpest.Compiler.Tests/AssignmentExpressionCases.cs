namespace Sharpest.Compiler.Tests;

public static class AssignmentExpressionCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("expr-class-take", "Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); return r.Value+b.Tag;", 17, 3);
        yield return Case("expr-inline-take", "Owner o=Make(1); Leaf r=(o.Child=MakeLeaf(7)); return r.Value+o.Tag;", 18, 2);
        yield return Case("expr-mixed-take", "Holder h=MakeHolder(1); Leaf r=(h.Value.Left.Child=MakeLeaf(7)); return r.Value+h.Value.Right.Value+h.Tag;", 12, 4);
        yield return Case("expr-aggregate-take", "Holder h=MakeHolder(1); Owner r=(h.Value.Left=Make(7)); return r.Child.Value+h.Value.Right.Value;", 9, 4);
        yield return Case("expr-inline-aggregate", "Bundle b=MakeBundle(1); Owner r=(b.Left=Make(7)); return r.Child.Value+b.Right.Value;", 9, 3);
        yield return Case("expr-sibling-chain", "Duo d=MakeDuo(1); d.Left.Child=d.Right=MakeLeaf(7); return d.Left.Child.Value+d.Left.Tag;", 17, 5);
        yield return Case("expr-self-chain", "Box b=MakeBox(1); b.Child=b.Child=MakeLeaf(7); return b.Child.Value;", 7, 3);
        yield return Case("expr-self-take", "Box b=MakeBox(5); Leaf r=(b.Child=b.Child); return r.Value+b.Tag;", 15, 2);
        yield return Case("expr-aggregate-self", "Bundle b=MakeBundle(5); Owner r=(b.Left=b.Left); return r.Child.Value+b.Right.Value;", 11, 2);
        yield return Case("expr-field-to-root", "Box b=MakeBox(1); Leaf r=MakeLeaf(2); r=b.Child=MakeLeaf(7); return r.Value;", 7, 4);
        yield return Case("expr-root-to-field", "Box b=MakeBox(1); Leaf r=MakeLeaf(2); b.Child=r=MakeLeaf(7); return b.Child.Value;", 7, 4);
        yield return Case("expr-sibling-take", "Bundle b=MakeBundle(5); Leaf r=(b.Left.Child=b.Right); return r.Value+b.Left.Tag;", 21, 2);
        yield return Case("expr-value-arguments", "Box b=MakeBox(1); return PairLeaves(b.Child=MakeLeaf(7),b.Child=MakeLeaf(8));", 78, 4);
        yield return Case("expr-aggregate-arguments", "Bundle b=MakeBundle(1); return Both(b.Left=Make(7),b.Left=Make(8));", 15, 4);
        yield return Case("expr-object-initializer", "Box b=MakeBox(1); Box c=new() { Child=(b.Child=MakeLeaf(7)), Tag=3 }; return c.Child.Value+b.Tag;", 17, 4);
        yield return Case("expr-struct-initializer", "Box b=MakeBox(1); Owner o=new() { Child=(b.Child=MakeLeaf(7)), Tag=3 }; return o.Child.Value+o.Tag;", 10, 3);
        yield return Case("expr-return", "Leaf r=AssignedReturn(7); return r.Value;", 7, 3);
        yield return Case("expr-ref-restored", "Box b=MakeBox(1); Leaf r=AssignedRestore(ref b,7); return r.Value+b.Child.Value;", 15, 4);
        yield return Case("expr-class-receiver", "Box b=MakeBox(1); int x=(b.Child=MakeLeaf(7)).Value; return x+b.Child.Value;", 14, 3);
        yield return Case("expr-aggregate-receiver", "Holder h=MakeHolder(1); int x=(h.Value.Left=Make(7)).Child.Value; return x+h.Value.Left.Tag;", 24, 4);
        yield return Case("expr-in-result", "Box b=MakeBox(1); int x=ReadLeaf(b.Child=MakeLeaf(7)); return x+b.Child.Value;", 14, 3);
        yield return Case("expr-in-aggregate", "Bundle b=MakeBundle(1); int x=Read(b.Left=Make(7)); return x+b.Left.Child.Value;", 14, 3);
        yield return Case("expr-conditional-true", "Box b=MakeBox(1); Leaf r=Test() ? (b.Child=MakeLeaf(7)) : MakeLeaf(9); return r.Value;", 7, 3);
        yield return Case("expr-conditional-false", "Box b=MakeBox(1); Leaf r=!Test() ? (b.Child=MakeLeaf(7)) : (b.Child=MakeLeaf(9)); return r.Value;", 9, 3);
        yield return Case("expr-branch-restore", "Box b=MakeBox(1); Leaf r; if(Test()) r=(b.Child=MakeLeaf(7)); else r=(b.Child=MakeLeaf(9)); b.Child=MakeLeaf(8); return r.Value+b.Child.Value;", 15, 4);
        yield return Case("expr-loop", "Box b=MakeBox(1); int sum=0; for(int i=0;i<3;i++) { Leaf r=(b.Child=MakeLeaf(i)); sum+=r.Value; } return sum+b.Tag;", 13, 5);
        yield return Case("expr-loop-discard", "Box b=MakeBox(1); int i=0,sum=0; for(;i<3;b.Child=MakeLeaf(++i)) sum+=b.Child.Value; return sum+b.Child.Value;", 7, 5);
        yield return Case("expr-partial-initialization", "Bundle b; Leaf r=(b.Left.Child=MakeLeaf(7)); b.Right=MakeLeaf(8); return r.Value+b.Right.Value;", 15, 2);
        yield return Case("expr-restore", "Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); b.Child=MakeLeaf(r.Value+1); return r.Value+b.Child.Value;", 15, 4);
        yield return Case("expr-aggregate-chain", "Bundle b=MakeBundle(5); Owner r=(b.Left=b.Left=Make(7)); return r.Child.Value+b.Right.Value;", 13, 3);
        yield return Case("expr-receiver-return", "Box b=MakeBox(1); return (b.Child=MakeLeaf(7)).Value;", 7, 3);
        yield return Case("expr-call-chain", "Box b=MakeBox(1); return ConsumeLeaf(PassLeaf(b.Child=MakeLeaf(7)));", 7, 3);
        yield return Case("expr-short-circuit", "Box b=MakeBox(5); bool value=false && ConsumeLeaf(b.Child=MakeLeaf(7))>0; return b.Child.Value;", 5, 2);
        yield return Case("expr-condition-restore", "Box b=MakeBox(1); bool value=ConsumeLeaf(b.Child=MakeLeaf(7))==7; b.Child=MakeLeaf(8); return value ? b.Child.Value : 0;", 8, 4);
        yield return Case("expr-ref-rhs", "Box b=MakeBox(5); Leaf r=(b.Child=SwapLeaf(ref b.Child,8)); return r.Value+b.Tag;", 15, 3);
        yield return Case("expr-aggregate-child-move", "Holder h=MakeHolder(1); Leaf r=(h.Value.Left=Make(7)).Child; return r.Value+h.Value.Left.Tag;", 24, 4);
        yield return Case("expr-in-disjoint", "Box b=MakeBox(1); return ReadAndValue(b.Child=MakeLeaf(7),b.Tag=3);", 10, 3);
        yield return Case("expr-root-aggregate-child", "Owner o=Make(5); Leaf r=(o=Make(7)).Child; return r.Value+o.Tag;", 24, 2);
        yield return Case("expr-aggregate-pass", "Holder h=MakeHolder(5); Owner r=(h.Value.Left=Pass(h.Value.Left)); return r.Child.Value+h.Value.Right.Value;", 11, 3);
        yield return Case("expr-deep-chain", "Holder h=MakeHolder(1); Leaf r=(h.Value.Left.Child=h.Value.Right=MakeLeaf(7)); return r.Value+h.Tag;", 10, 4);
        yield return Case("expr-copy-in-snapshot", "int value=1; return SnapshotInt(value=7,value=8);", 78, 0);
        yield return Case("expr-copy-struct-in-snapshot", "Coord p=new() { X=1 }; return SnapshotCoord(p=new() { X=7 },p=new() { X=8 });", 78, 0);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];

    public static string Source(string body) => "struct Coord { public int X; }\n" + FieldAssignmentCases.Source(body).Replace("public static int Main()", """
        static int SnapshotInt(in int value,int next) => value*10+next;
        static int SnapshotCoord(in Coord value,Coord next) => value.X*10+next.X;
        static int PairLeaves(Leaf left,Leaf right) => left.Value*10+right.Value;
        static Leaf AssignedReturn(int value) { Box b=MakeBox(1); return b.Child=MakeLeaf(value); }
        static Leaf AssignedRestore(ref Box b,int value)
        {
            Leaf result=(b.Child=MakeLeaf(value));
            b.Child=MakeLeaf(value+1);
            return result;
        }
        public static int Main()
        """);
}
