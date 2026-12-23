namespace Sharpest.Compiler.Tests;

public static class OwnedArrayCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("owned-array-explicit", "Leaf[] a=new Leaf[2] { Make(7),Make(8) }; return a[0].Value+a[1].Value;",15,3);
        yield return Case("owned-array-inferred", "var a=new[] { Make(7),Make(8) }; return a.Length;",2,3);
        yield return Case("owned-array-context", "Leaf[] a={ Make(7) }; return a[0].Value;",7,2);
        yield return Case("owned-array-empty", "Leaf[] a=new Leaf[0]; return a.Length;",0,0);
        yield return Case("owned-array-empty-list", "Entry[] a=new Entry[] { }; return a.Length;",0,0);
        yield return Case("owned-array-struct", "Entry[] a={ MakeEntry(1),MakeEntry(7) }; return a[0].Left.Value+a[1].Right.Value+a[1].Tag;",18,5);
        yield return Case("owned-array-move", "Leaf[] a=MakeArray(7); Leaf[] b=a; return b[1].Value;",8,3);
        yield return Case("owned-array-pass-return", "Leaf[] a=MakeArray(7); Leaf[] b=Pass(a); return b[1].Value;",8,3);
        yield return Case("owned-array-replace-element", "Leaf[] a=MakeArray(7); a[0]=Make(9); return a[0].Value+a[1].Value;",17,4);
        yield return Case("owned-array-copy-field", "Leaf[] a=MakeArray(7); a[0].Value=11; return a[0].Value;",11,3);
        yield return Case("owned-array-owned-field", "Entry[] a={ MakeEntry(1) }; a[0].Left=Make(9); return a[0].Left.Value+a[0].Right.Value;",11,4);
        yield return Case("owned-array-readonly", "Leaf[] a=MakeArray(7); return Sum(a);",15,3);
        yield return Case("owned-array-fill-span", "Leaf[] a=MakeArray(1); Span<Leaf> s=a; Fill(s,7); return Sum(a);",15,5);
        yield return Case("owned-array-tail", "Leaf[] a=MakeArray(7); Span<Leaf> s=a; var t=Tail(s); t[0].Value=11; return a[1].Value;",11,3);
        yield return Case("owned-array-ref-element", "Leaf[] a=MakeArray(7); ref Leaf r=ref a[0]; r=Make(9); return a[0].Value;",9,4);
        yield return Case("owned-array-replace-return", "Leaf[] a=MakeArray(7); Leaf old=Replace(ref a[0],9); return old.Value+a[0].Value;",16,4);
        yield return Case("owned-array-exchange", "Leaf[] a=MakeArray(7); Leaf old=Exchange(ref a[0],Make(9)); return old.Value+a[0].Value;",16,4);
        yield return Case("owned-array-replace-struct", "Entry[] a={ MakeEntry(1) }; Entry old=ReplaceEntry(ref a[0],7); return old.Left.Value+a[0].Right.Value;",9,5);
        yield return Case("owned-array-struct-return-view", "Entry[] a={ MakeEntry(1),MakeEntry(7) }; var t=EntryTail(a); return t[0].Right.Value+t[0].Tag;",17,5);
        yield return Case("owned-array-empty-view", "Leaf[] a=new Leaf[0]; ReadOnlySpan<Leaf> s=a; return s.Length;",0,0);
        yield return Case("owned-array-loop", "int sum=0; for(int i=0;i<3;i++) { Leaf[] a=MakeArray(i); sum+=a[0].Value; } return sum;",3,9);
        yield return Case("owned-array-overwrite", "Leaf[] a=MakeArray(1); a=MakeArray(7); return a[0].Value;",7,6);
        yield return Case("owned-array-class-owner", "Shelf h=new() { Values=MakeArray(7) }; return h.Values[1].Value;",8,4);
        yield return Case("owned-array-field-move", "Shelf h=new() { Values=MakeArray(7) }; Leaf[] a=h.Values; h.Values=new Leaf[0]; return a[0].Value;",7,4);
        yield return Case("owned-array-struct-owner", "Holder h=new() { Values=new Entry[] { MakeEntry(7) },Tag=3 }; return h.Values[0].Left.Value+h.Tag;",10,3);
        yield return Case("owned-array-temporary", "return Read(MakeArray(7)[1]);",8,3);
        yield return Case("owned-array-initializer-move", "Leaf value=Make(7); Leaf[] a={ value }; return a[0].Value;",7,2);
        yield return Case("owned-array-replace-field-return", "Entry[] a={ MakeEntry(1) }; Leaf old=Replace(ref a[0].Left,7); return old.Value+a[0].Left.Value;",8,4);
        yield return Case("owned-array-readonly-element", "Entry[] a={ MakeEntry(7) }; ref readonly Entry r=ref a[0]; return r.Left.Value+r.Tag;",16,3);
        yield return Case("owned-array-recursive", "Tree t=new() { Value=1,Children=new Tree[] { new() { Value=2,Children=new Tree[0] } } }; return t.Children[0].Value;",2,3);
        yield return Case("owned-array-conditional-initializer", "int n=1; Leaf[] a={ n==1 ? Make(7) : Make(1),Make(8) }; return Sum(a);",15,3);
        yield return Case("owned-array-index-once", "Leaf[] a=MakeArray(7); int i=0; Leaf old=Replace(ref a[Next(ref i)],9); return old.Value+a[0].Value+i;",17,4);
        yield return Case("owned-array-return-ref-element", "Leaf[] a=MakeArray(7); ref Leaf r=ref Identity(ref a[1]); r=Make(9); return a[1].Value;",9,4);
        yield return Case("owned-array-view-replace", "Leaf[] a=MakeArray(7); Span<Leaf> s=a; Leaf old=Replace(ref s[1],9); return old.Value+s[1].Value;",17,4);
        yield return Case("owned-array-two-phase", "Leaf[] a=MakeArray(7); Leaf old=Replace(ref a[0],a[1].Value); return old.Value+a[0].Value;",15,4);
        yield return Case("owned-array-struct-two-phase", "Entry[] a={ MakeEntry(1) }; Entry old=ReplaceEntry(ref a[0],a[0].Tag); return old.Left.Value+a[0].Right.Value;",5,5);
        yield return Case("owned-array-frozen-root-return", "Leaf[] a=MakeArray(7); ref readonly Leaf[] r=ref Freeze(in a); return r[1].Value;",8,3);
        yield return Case("owned-array-in-view-return", "Leaf[] a=MakeArray(7); var s=Window(in a); return s[1].Value;",8,3);
        yield return Case("owned-array-recursive-read", "Leaf[] a=MakeArray(7); return Accumulate(in a,3);",56,3);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }
    public static string Source(string body) => """
        using System;
        public class Leaf { public int Value; }
        public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
        public class Shelf { public Leaf[] Values; }
        public struct Holder { public Entry[] Values; public int Tag; }
        public class Tree { public int Value; public Tree[] Children; }
        public static class Program
        {
            static Leaf Make(int n) => new() { Value=n };
            static Leaf[] MakeArray(int n) => new[] { Make(n),Make(n+1) };
            static Entry MakeEntry(int n) => new() { Left=Make(n),Right=Make(n+1),Tag=n+2 };
            static Leaf[] Pass(Leaf[] a) => a;
            static Leaf Replace(ref Leaf value,int n) { Leaf old=value; value=Make(n); return old; }
            static Leaf Exchange(ref Leaf value,Leaf next) { Leaf old=value; value=next; return old; }
            static Entry ReplaceEntry(ref Entry value,int n) { Entry old=value; value=MakeEntry(n); return old; }
            static void Fill(Span<Leaf> values,int n) { for(int i=0;i<values.Length;i++) values[i]=Make(n+i); }
            static int Sum(ReadOnlySpan<Leaf> values) { int sum=0; for(int i=0;i<values.Length;i++) sum+=values[i].Value; return sum; }
            static int Read(in Leaf value) => value.Value;
            static ref Leaf Identity(ref Leaf value) => ref value;
            static Span<Leaf> Tail(Span<Leaf> values) => values.Slice(1);
            static ReadOnlySpan<Entry> EntryTail(ReadOnlySpan<Entry> values) => values.Slice(1);
            static ref readonly Leaf[] Freeze(in Leaf[] values) => ref values;
            static ReadOnlySpan<Leaf> Window(in Leaf[] values) => values;
            static int Accumulate(in Leaf[] values,int depth) { if(depth==0) return values[0].Value; return Accumulate(in values,depth-1)*2; }
            static int Next(ref int n) { int old=n; n++; return old; }
            public static int Main()
        """ + " { " + body + " } }";
}
