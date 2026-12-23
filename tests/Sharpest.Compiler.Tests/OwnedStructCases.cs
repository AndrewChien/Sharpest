namespace Sharpest.Compiler.Tests;

public static class OwnedStructCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("owned-struct-uninitialized-unused", "Owner o; return 0;", 0, 0);
        yield return Case("owned-struct-inline", "Owner o=new() { Child=new() { Value=5 } }; return o.Child.Value+o.Tag;", 5, 1);
        yield return Case("owned-struct-child-move", "Leaf child=MakeLeaf(7); Owner o=new() { Child=child }; return o.Child.Value;", 7, 1);
        yield return Case("owned-struct-return", "Owner o=Make(7); return o.Child.Value+o.Tag;", 24, 1);
        yield return Case("owned-struct-move", "Owner a=Make(5); Owner b=a; return b.Child.Value;", 5, 1);
        yield return Case("owned-struct-pass", "Owner a=Make(5); Owner b=Pass(a); return b.Child.Value;", 5, 1);
        yield return Case("owned-struct-self-move", "Owner a=Make(5); a=a; return a.Child.Value;", 5, 1);
        yield return Case("owned-struct-consume", "Owner a=Make(5); return Consume(a);", 5, 1);
        yield return Case("owned-struct-overwrite", "Owner a=Make(5); a=Make(9); return a.Child.Value;", 9, 2);
        yield return Case("owned-struct-move-overwrite", "Owner a=Make(5); Owner b=Make(9); a=b; return a.Child.Value;", 9, 2);
        yield return Case("owned-struct-assignment-value", "Owner a=Make(5); Owner b=(a=Make(9)); return b.Child.Value;", 9, 2);
        yield return Case("owned-struct-conditional", "Owner a=Test() ? Make(3) : Make(9); return a.Child.Value;", 3, 1);
        yield return Case("owned-struct-conditional-discard", "Discard(Test() ? Make(3) : Make(9)); return 0;", 0, 1);
        yield return Case("owned-struct-discard", "Make(5); return 0;", 0, 1);
        yield return Case("owned-struct-temporary", "return Make(8).Child.Value;", 8, 1);
        yield return Case("owned-struct-nested", "Bundle b=MakeBundle(5); return b.Left.Child.Value+b.Right.Value+b.Tag;", 18, 2);
        yield return Case("owned-struct-nested-move", "Bundle a=MakeBundle(5); Bundle b=a; return b.Left.Child.Value;", 5, 2);
        yield return Case("owned-struct-class-field", "Holder h=MakeHolder(5); return h.Value.Left.Child.Value+h.Tag;", 8, 3);
        yield return Case("owned-struct-class-struct", "Wrapper w=new() { Holder=MakeHolder(5), Tail=Make(9) }; return w.Holder.Value.Left.Child.Value+w.Tail.Child.Value;", 14, 4);
        yield return Case("owned-struct-replace-child", "Owner o=Make(5); o.Child=MakeLeaf(o.Child.Value+2); return o.Child.Value+o.Tag;", 22, 2);
        yield return Case("owned-struct-replace-nested", "Bundle b=MakeBundle(5); b.Left=Make(9); return b.Left.Child.Value+b.Right.Value;", 15, 3);
        yield return Case("owned-struct-replace-class-field", "Holder h=MakeHolder(5); h.Value=MakeBundle(9); return h.Value.Left.Child.Value+h.Value.Right.Value;", 19, 5);
        yield return Case("owned-struct-replace-through-class", "Holder h=MakeHolder(5); h.Value.Left.Child=MakeLeaf(9); return h.Value.Left.Child.Value+h.Value.Right.Value;", 15, 4);
        yield return Case("owned-struct-discard-reverse-init", "new Bundle() { Right=MakeLeaf(3), Left=Make(5) }; return 0;", 0, 2);
        yield return Case("owned-struct-initializer-order", "int i=0; Bundle b=new() { Right=MakeLeaf(++i), Left=new() { Tag=++i, Child=MakeLeaf(++i) }, Tag=++i }; return b.Right.Value*1000+b.Left.Tag*100+b.Left.Child.Value*10+b.Tag;", 1234, 2);
        yield return Case("owned-struct-loop-jumps", "int sum=0; for(int i=0;i<4;i++) { Owner o=Make(i); if(i==1) continue; if(i==3) break; sum+=o.Child.Value; } return sum;", 2, 4);
        yield return Case("owned-struct-loop-replace", "Owner o=Make(0); for(int i=0;i<3;i++) o=Make(o.Child.Value+1); return o.Child.Value;", 3, 4);
        yield return Case("owned-struct-scope-return", "Owner a=Make(1); { Bundle b=MakeBundle(2); return a.Child.Value+b.Left.Child.Value; }", 3, 3);
        yield return Case("owned-struct-in", "Owner o=Make(6); return Read(in o)+Read(o)+Read(Make(3));", 15, 2);
        yield return Case("owned-struct-in-field", "Holder h=MakeHolder(6); return Read(in h.Value.Left);", 6, 3);
        yield return Case("owned-struct-ref", "Owner o=Make(6); Change(ref o,9); return o.Child.Value;", 9, 2);
        yield return Case("owned-struct-ref-nested", "Holder h=MakeHolder(6); Change(ref h.Value.Left,9); return h.Value.Left.Child.Value+h.Value.Right.Value;", 16, 4);
        yield return Case("owned-struct-ref-return-old", "Owner o=Make(4); Owner old=Swap(ref o,9); return old.Child.Value+o.Child.Value;", 13, 2);
        yield return Case("owned-struct-ref-field-return-old", "Bundle b=MakeBundle(4); Owner old=Swap(ref b.Left,9); return old.Child.Value+b.Left.Child.Value+b.Right.Value;", 18, 3);
        yield return Case("owned-struct-ref-payload", "Owner o=Make(5); Bump(ref o.Child.Value); return o.Child.Value;", 6, 1);
        yield return Case("owned-struct-ref-disjoint", "Bundle b=MakeBundle(5); ChangeTwo(ref b.Left,ref b.Right); return b.Left.Child.Value+b.Right.Value;", 17, 4);
        yield return Case("owned-struct-arguments", "return Both(Make(3),Make(4));", 7, 2);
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
        struct Bundle { public Owner Left; public Leaf Right; public int Tag; }
        class Holder { public Bundle Value; public int Tag; }
        struct Wrapper { public Holder Holder; public Owner Tail; }
        public static class Program
        {
            static Leaf MakeLeaf(int value) => new() { Value=value };
            static Owner Make(int value) => new() { Child=MakeLeaf(value), Tag=value+10 };
            static Bundle MakeBundle(int value) => new() { Left=Make(value), Right=MakeLeaf(value+1), Tag=value+2 };
            static Holder MakeHolder(int value) => new() { Value=MakeBundle(value), Tag=3 };
            static Owner Pass(Owner o) => o;
            static int Consume(Owner o) => o.Child.Value;
            static void Discard(Owner o) { }
            static bool Test() => true;
            static int Both(Owner a,Owner b) => a.Child.Value+b.Child.Value;
            static int Read(in Owner o) => o.Child.Value;
            static void Bump(ref int value) { value++; }
            static void Change(ref Owner o,int next) { o=Make(next); }
            static Owner Swap(ref Owner o,int next) { Owner old=o; o=Make(next); return old; }
            static void ChangeTwo(ref Owner a,ref Leaf b) { a=Make(8); b=MakeLeaf(9); }
            public static int Main()
            {
        """ + body + "\n} }";
}
