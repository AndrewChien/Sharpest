namespace Sharpest.Compiler.Tests;

public static class FieldAssignmentCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("assign-inline-self", "Owner o=Make(5); o.Child=o.Child; return Consume(o);", 5, 1);
        yield return Case("assign-class-self", "Box b=MakeBox(5); b.Child=b.Child; return b.Child.Value+b.Tag;", 15, 2);
        yield return Case("assign-inline-sibling", "Bundle b=MakeBundle(5); b.Left.Child=b.Right; return b.Left.Child.Value+b.Left.Tag;", 21, 2);
        yield return Case("assign-class-sibling", "Duo d=MakeDuo(5); d.Right=d.Left.Child; return d.Right.Value+d.Left.Tag;", 15, 4);
        yield return Case("assign-nested-sibling", "Duo d=MakeDuo(5); d.Left.Child=d.Right; return d.Left.Child.Value;", 6, 4);
        yield return Case("assign-mixed-sibling", "Holder h=MakeHolder(5); h.Value.Left.Child=h.Value.Right; return h.Value.Left.Child.Value+h.Tag;", 9, 3);
        yield return Case("assign-scalar-nested", "Box b=MakeBox(5); b.Tag=(b.Child.Value=7); return b.Tag+b.Child.Value;", 14, 2);
        yield return Case("assign-scalar-compound", "Box b=MakeBox(5); b.Tag+=(b.Child.Value=7); return b.Tag;", 17, 2);
        yield return Case("assign-scalar-increment", "Box b=MakeBox(5); b.Tag=++b.Tag; return b.Tag;", 11, 2);
        yield return Case("assign-scalar-ref-self", "Box b=MakeBox(5); b.Tag=Set(ref b.Tag,17); return b.Tag;", 17, 2);
        yield return Case("assign-scalar-ref-sibling", "Box b=MakeBox(5); b.Tag=SetLeaf(ref b.Child,8); return b.Tag+b.Child.Value;", 16, 3);
        yield return Case("assign-class-ref-self", "Box b=MakeBox(5); b.Child=SwapLeaf(ref b.Child,8); return b.Child.Value+b.Tag;", 15, 3);
        yield return Case("assign-class-pass-self", "Box b=MakeBox(5); b.Child=PassLeaf(b.Child); return b.Child.Value;", 5, 2);
        yield return Case("assign-class-consume-self", "Box b=MakeBox(5); b.Child=MakeLeaf(ConsumeLeaf(b.Child)+1); return b.Child.Value;", 6, 3);
        yield return Case("assign-inline-root-consume", "Owner o=Make(5); o.Tag=Consume(o); return o.Tag;", 5, 1);
        yield return Case("assign-inline-root-take", "Owner o=Make(5); o.Child=TakeOwner(o); return o.Child.Value;", 5, 1);
        yield return Case("assign-inline-root-replace", "Owner o=Make(5); o.Tag=ReplaceRoot(ref o,7); return o.Tag+o.Child.Value;", 15, 2);
        yield return Case("assign-inline-subtree-self", "Bundle b=MakeBundle(5); b.Left=Pass(b.Left); return b.Left.Child.Value+b.Right.Value;", 11, 2);
        yield return Case("assign-inline-root-extract", "Bundle b=MakeBundle(5); b.Left.Child=TakeBundle(b); return b.Left.Child.Value;", 6, 2);
        yield return Case("assign-inline-aggregate-replace", "Holder h=MakeHolder(5); h.Value.Left.Tag=ReplaceBundle(ref h.Value,7); return h.Value.Left.Tag+h.Value.Left.Child.Value;", 16, 5);
        yield return Case("assign-class-sibling-ref", "Duo d=MakeDuo(5); d.Left.Child=SwapLeaf(ref d.Right,8); return d.Left.Child.Value+d.Right.Value;", 14, 5);
        yield return Case("assign-conditional-take", "Duo d=MakeDuo(5); d.Right=Test() ? d.Left.Child : MakeLeaf(9); return d.Right.Value;", 5, 4);
        yield return Case("assign-conditional-replace", "Owner o=Make(5); o.Tag=Test() ? ReplaceRoot(ref o,7) : 0; return o.Tag+o.Child.Value;", 15, 2);
        yield return Case("assign-loop", "Duo d=MakeDuo(5); for(int i=0;i<3;i++) { d.Right=d.Left.Child; d.Left.Child=MakeLeaf(i+6); } return d.Right.Value+d.Left.Child.Value;", 15, 7);
        yield return Case("assign-swap-inline", "Bundle b=MakeBundle(5); Leaf old=b.Left.Child; b.Left.Child=b.Right; b.Right=old; return b.Left.Child.Value*10+b.Right.Value;", 65, 2);
        yield return Case("assign-deep-payload", "Duo d=MakeDuo(5); d.Left.Child.Value=(d.Left.Tag=7); return d.Left.Child.Value+d.Left.Tag;", 14, 4);
        yield return Case("assign-in-field-read", "Box b=MakeBox(5); b.Tag=ReadLeaf(in b.Child); return b.Tag;", 5, 2);
        yield return Case("assign-in-parent-read", "Owner o=Make(5); o.Tag=Read(in o); return o.Tag+o.Child.Value;", 10, 1);
        yield return Case("assign-ref-context-disjoint", "Box b=MakeBox(5); Set(ref b.Tag,b.Child.Value=7); return b.Tag+b.Child.Value;", 14, 2);
        yield return Case("assign-in-context-disjoint", "Box b=MakeBox(5); return ReadAndValue(in b.Child,b.Tag=7);", 12, 2);
        yield return Case("assign-partial-class-self", "Box b=MakeBox(5); Leaf old=b.Child; b.Child=MakeLeaf(b.Tag); return old.Value+b.Child.Value;", 15, 3);
        yield return Case("assign-partial-inline-copy", "Bundle b; b.Right=MakeLeaf(5); b.Left.Child=b.Right; return b.Left.Child.Value;", 5, 1);
        yield return Case("assign-disjoint-after-root-move", "Owner o=Make(5); Owner old=o; o.Child=MakeLeaf(7); o.Tag=Consume(old); return o.Tag+o.Child.Value;", 12, 2);
        yield return Case("assign-loop-inline-consume", "Owner o=Make(1); int sum=0; for(int i=0;i<3;i++) { o.Tag=Consume(o); sum+=o.Tag; o=Make(i+2); } return sum+o.Child.Value;", 10, 4);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];

    public static string Source(string body) => FieldMoveCases.Source(body).Replace("public static int Main()", """
        static Leaf PassLeaf(Leaf leaf) => leaf;
        static Leaf TakeBundle(Bundle b) => b.Right;
        static Leaf SwapLeaf(ref Leaf leaf,int next) { Leaf old=leaf; leaf=MakeLeaf(next); return old; }
        static int SetLeaf(ref Leaf leaf,int next) { leaf=MakeLeaf(next); return next; }
        static int ReplaceRoot(ref Owner o,int next) { o=Make(next); return next+1; }
        static int ReplaceBundle(ref Bundle b,int next) { b=MakeBundle(next); return next+2; }
        static int ReadAndValue(in Leaf leaf,int next) => leaf.Value+next;
        static int Frozen(in Box b,int next) => b.Tag+next;
        static int MutateBox(ref Box b,int next) => next;
        public static int Main()
        """);
}
