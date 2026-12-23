namespace Sharpest.Compiler.Tests;

public static class FieldMoveCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("field-take-class", "Box b=MakeBox(5); Leaf leaf=b.Child; return leaf.Value+b.Tag;", 15, 2);
        yield return Case("field-take-struct", "Owner o=Make(5); Leaf leaf=o.Child; return leaf.Value+o.Tag;", 20, 1);
        yield return Case("field-take-inline", "Bundle b=MakeBundle(5); Owner left=b.Left; return left.Child.Value+b.Right.Value+b.Tag;", 18, 2);
        yield return Case("field-take-nested-class", "Duo d=MakeDuo(5); Leaf leaf=d.Left.Child; return leaf.Value+d.Left.Tag+d.Right.Value;", 21, 4);
        yield return Case("field-take-struct-in-class", "Holder h=MakeHolder(5); Owner left=h.Value.Left; return left.Child.Value+h.Value.Right.Value+h.Tag;", 14, 3);
        yield return Case("field-restore-class", "Box b=MakeBox(5); Leaf old=b.Child; b.Child=MakeLeaf(9); return old.Value+b.Child.Value;", 14, 3);
        yield return Case("field-restore-struct", "Owner o=Make(5); Leaf old=o.Child; o.Child=MakeLeaf(9); Owner moved=o; return old.Value+Consume(moved);", 14, 2);
        yield return Case("field-restore-inline", "Bundle b=MakeBundle(5); Owner old=b.Left; b.Left=Make(9); Bundle moved=b; return old.Child.Value+moved.Left.Child.Value+moved.Right.Value;", 20, 3);
        yield return Case("field-restore-nested", "Duo d=MakeDuo(5); Leaf old=d.Left.Child; d.Left.Child=MakeLeaf(9); Duo moved=d; return old.Value+moved.Left.Child.Value+moved.Right.Value;", 20, 5);
        yield return Case("field-put-back", "Owner o=Make(5); Leaf old=o.Child; o.Child=old; return Consume(o);", 5, 1);
        yield return Case("field-return-class", "Leaf leaf=TakeBox(MakeBox(7)); return leaf.Value;", 7, 2);
        yield return Case("field-return-struct", "Leaf leaf=TakeOwner(Make(7)); return leaf.Value;", 7, 1);
        yield return Case("field-return-deep", "Leaf leaf=TakeDuo(MakeDuo(7)); return leaf.Value;", 7, 4);
        yield return Case("field-return-inline", "Owner left=TakeHolder(MakeHolder(7)); return left.Child.Value+left.Tag;", 24, 3);
        yield return Case("field-temporary-class", "Leaf leaf=MakeBox(7).Child; return leaf.Value;", 7, 2);
        yield return Case("field-temporary-inline", "Owner left=MakeBundle(7).Left; return left.Child.Value;", 7, 2);
        yield return Case("field-conditional-take", "Box b=MakeBox(5); Leaf leaf=Test() ? b.Child : MakeLeaf(9); return leaf.Value+b.Tag;", 15, 2);
        yield return Case("field-conditional-restore", "Owner o=Make(5); if(Test()) { Leaf leaf=o.Child; o.Child=MakeLeaf(9); } return Consume(o);", 9, 2);
        yield return Case("field-partial-overwrite", "Bundle b=MakeBundle(5); Owner old=b.Left; b=MakeBundle(9); return old.Child.Value+b.Left.Child.Value;", 14, 4);
        yield return Case("field-partial-overwrite-class", "Box b=MakeBox(5); Leaf old=b.Child; b=MakeBox(9); return old.Value+b.Child.Value;", 14, 4);
        yield return Case("field-partial-overwrite-nested", "Holder h=MakeHolder(5); Owner old=h.Value.Left; h.Value=MakeBundle(9); return old.Child.Value+h.Value.Left.Child.Value;", 14, 5);
        yield return Case("field-take-disjoint-ref", "Owner o=Make(5); return Set(ref o.Tag,ConsumeLeaf(o.Child));", 5, 1);
        yield return Case("field-take-disjoint-borrow", "Bundle b=MakeBundle(5); Owner left=b.Left; return ReadLeaf(in b.Right)+Consume(left);", 11, 2);
        yield return Case("field-ref-restore", "Owner o=Make(5); Leaf old=SwapChild(ref o); return old.Value+Consume(o);", 14, 2);
        yield return Case("field-ref-class-restore", "Box b=MakeBox(5); Leaf old=SwapBoxChild(ref b); return old.Value+b.Child.Value;", 14, 3);
        yield return Case("field-loop-take", "int sum=0; for(int i=0;i<4;i++) { Owner o=Make(i); Leaf leaf=o.Child; if(i==1) continue; if(i==3) break; sum+=leaf.Value; } return sum;", 2, 4);
        yield return Case("field-loop-restore", "Owner o=Make(1); int sum=0; for(int i=0;i<3;i++) { Leaf old=o.Child; o.Child=MakeLeaf(i+2); sum+=old.Value; } return sum+o.Child.Value;", 10, 4);
        yield return Case("field-partial-init", "Owner o; o.Tag=7; o.Child=MakeLeaf(5); return o.Tag+Consume(o);", 12, 1);
        yield return Case("field-partial-init-reverse", "Owner o; o.Child=MakeLeaf(5); o.Tag=7; return o.Tag+Consume(o);", 12, 1);
        yield return Case("field-partial-init-drop", "Owner o; o.Child=MakeLeaf(5); return 0;", 0, 1);
        yield return Case("field-partial-init-nested", "Bundle b; b.Left.Child=MakeLeaf(5); b.Right=MakeLeaf(6); b.Left.Tag=3; b.Tag=4; return b.Left.Child.Value+b.Right.Value+b.Left.Tag+b.Tag;", 18, 2);
        yield return Case("field-partial-init-branch", "Owner o; if(Test()) o.Child=MakeLeaf(3); else o.Child=MakeLeaf(7); o.Tag=5; return Consume(o);", 3, 1);
        yield return Case("field-partial-init-scope", "Owner o; { o.Child=MakeLeaf(5); } return 0;", 0, 1);
        yield return Case("field-child-outlives-parent", "Leaf escaped; { Box b=MakeBox(5); escaped=b.Child; } return escaped.Value;", 5, 2);
        yield return Case("field-rebuild-moved-root", "Owner o=Make(5); Owner old=o; o.Tag=3; o.Child=MakeLeaf(7); return Consume(old)+Consume(o);", 12, 2);
        yield return Case("field-partial-branch-drop", "Bundle b; b.Right=MakeLeaf(6); if(Test()) b.Left.Child=MakeLeaf(5); return b.Right.Value;", 6, 2);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];

    public static string Source(string body) => """
        class Box { public Leaf Child; public int Tag; }
        class Duo { public Box Left; public Leaf Right; public int Tag; }
        """ + OwnedStructCases.Source(body).Replace("public static int Main()", """
            static Box MakeBox(int value) => new() { Child=MakeLeaf(value), Tag=10 };
            static Duo MakeDuo(int value) => new() { Left=MakeBox(value), Right=MakeLeaf(value+1) };
            static Leaf TakeBox(Box box) => box.Child;
            static Leaf TakeOwner(Owner owner) => owner.Child;
            static Leaf TakeDuo(Duo duo) => duo.Left.Child;
            static Owner TakeHolder(Holder holder) => holder.Value.Left;
            static int ConsumeLeaf(Leaf leaf) => leaf.Value;
            static int ReadLeaf(in Leaf leaf) => leaf.Value;
            static int Set(ref int target,int value) { target=value; return target; }
            static Leaf SwapChild(ref Owner o) { Leaf old=o.Child; o.Child=MakeLeaf(9); return old; }
            static Leaf SwapBoxChild(ref Box b) { Leaf old=b.Child; b.Child=MakeLeaf(9); return old; }
            public static int Main()
            """);
}
