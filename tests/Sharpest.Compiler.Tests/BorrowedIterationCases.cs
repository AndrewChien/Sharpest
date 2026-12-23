namespace Sharpest.Compiler.Tests;

public static class BorrowedIterationCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("borrow-list", "List<Leaf> a=Build(3); int n=0; foreach(var item in a) n+=item.Value; return n+a.Count;",9,4);
        yield return Case("borrow-array", "Leaf[] a=MakeArray(3); int n=0; foreach(Leaf item in a) n+=Read(in item); return n+a.Length;",15,4);
        yield return Case("borrow-list-temporary", "int n=0; foreach(var item in Build(3)) n+=item.Value; return n;",6,4);
        yield return Case("borrow-array-temporary", "int n=0; foreach(var item in MakeArray(3)) n+=item.Value; return n;",12,4);
        yield return Case("borrow-int", "int[] a={ 1,3,7 }; int n=0; foreach(int item in a) n+=item; return n+a[0];",12,1);
        yield return Case("borrow-bool", "List<bool> a=new(5); a.Add(true); a.Add(false); int n=0; foreach(bool item in a) if(item) n++; return n;",1,1);
        yield return Case("borrow-copy-struct", "Point[] a={ new() { X=3,Y=7 } }; int n=0; foreach(var item in a) { var copy=item; copy.X++; n=copy.X+copy.Y; } return n+a[0].X;",14,1);
        yield return Case("borrow-owned-struct", "List<Entry> a=new(2); a.Add(MakeEntry(3)); int n=0; foreach(var item in a) n=item.Left.Value+item.Right.Value+item.Tag; return n+a[0].Tag;",17,3);
        yield return Case("borrow-empty-struct", "List<Empty> a=new(3); a.Add(new()); int n=0; foreach(var item in a) n++; return n;",1,1);
        yield return Case("borrow-empty-list", "List<Leaf> a=new(); foreach(var item in a) return 7; return a.Count;",0,0);
        yield return Case("borrow-reserved-empty", "List<Leaf> a=new(5); foreach(var item in a) return 7; return a.Count;",0,1);
        yield return Case("borrow-empty-array", "foreach(var item in new Leaf[0]) return 7; return 0;",0,0);
        yield return Case("borrow-spare", "List<Leaf> a=new(5); a.Add(Make(7)); int n=0; foreach(var item in a) n+=item.Value; return n;",7,2);
        yield return Case("borrow-span", "int[] a={ 1,3,7 }; Span<int> s=a; int n=0; foreach(var item in s) n+=item; s[0]=n; return a[0];",11,1);
        yield return Case("borrow-readonly-span", "Leaf[] a=MakeArray(1); ReadOnlySpan<Leaf> s=a; int n=0; foreach(var item in s) n+=item.Value; return n;",6,4);
        yield return Case("borrow-list-span", "List<Leaf> a=Build(3); Span<Leaf> s=CollectionsMarshal.AsSpan(a); int n=0; foreach(var item in s.Slice(1,2)) n+=item.Value; return n;",5,4);
        yield return Case("borrow-qualified-list-span", "List<Leaf> a=Build(2); var s=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a); return s.Length+s[0].Value;",3,3);
        yield return Case("borrow-list-readonly-view", "List<Leaf> a=Build(2); ReadOnlySpan<Leaf> s=CollectionsMarshal.AsSpan(a); int n=0; foreach(var item in s) n+=item.Value; return n;",3,3);
        yield return Case("borrow-ref-int", "int[] a={ 1,3,7 }; foreach(ref var item in a.AsSpan()) item+=2; return a[0]+a[2];",12,1);
        yield return Case("borrow-ref-bool", "List<bool> a=new(3); a.Add(true); foreach(ref bool item in CollectionsMarshal.AsSpan(a)) item=false; return a[0] ? 1 : 7;",7,1);
        yield return Case("borrow-ref-class-payload", "List<Leaf> a=Build(2); foreach(ref Leaf item in CollectionsMarshal.AsSpan(a)) item.Value+=2; return a[0].Value+a[1].Value;",7,3);
        yield return Case("borrow-ref-class-replace", "Leaf[] a=MakeArray(1); foreach(ref var item in a.AsSpan()) item=Make(7); return a[0].Value+a[2].Value;",14,7);
        yield return Case("borrow-ref-struct-replace", "List<Entry> a=new(1); a.Add(MakeEntry(1)); foreach(ref var item in CollectionsMarshal.AsSpan(a)) item=MakeEntry(7); return a[0].Tag;",9,5);
        yield return Case("borrow-ref-restored", "List<Leaf> a=Build(2); foreach(ref var item in CollectionsMarshal.AsSpan(a)) ReplaceLeaf(ref item); return a[0].Value+a[1].Value;",14,5);
        yield return Case("borrow-ref-readonly-int", "int[] a={ 1,3,7 }; int n=0; foreach(ref readonly var item in a.AsSpan()) n+=item; return n;",11,1);
        yield return Case("borrow-ref-readonly-owned", "List<Leaf> a=Build(2); ReadOnlySpan<Leaf> s=CollectionsMarshal.AsSpan(a); int n=0; foreach(ref readonly Leaf item in s) n+=Read(in item); return n;",3,3);
        yield return Case("borrow-break", "List<Leaf> a=Build(3); int n=0; foreach(var item in a) { n+=item.Value; if(item.Value==2) break; } a.Add(Make(7)); return n+a.Count;",7,5);
        yield return Case("borrow-continue", "int n=0; foreach(var item in Build(3)) { if(item.Value==2) continue; n+=item.Value; } return n;",4,4);
        yield return Case("borrow-return", "return BorrowFirst(Build(3));",1,4);
        yield return Case("borrow-return-temporary", "foreach(var item in Build(3)) return item.Value; return 0;",1,4);
        yield return Case("borrow-ref-continue-break", "int[] a={ 1,3,7 }; foreach(ref var item in a.AsSpan()) { if(item==1) continue; item++; break; } return a[0]+a[1]+a[2];",12,1);
        yield return Case("borrow-nested-shared", "List<Leaf> a=Build(2); int n=0; foreach(var x in a) foreach(var y in a) n+=x.Value*y.Value; return n;",9,3);
        yield return Case("borrow-nested-temporary", "int n=0; foreach(var x in Build(2)) foreach(var y in Build(2)) { n+=x.Value*y.Value; if(y.Value==2) break; } return n;",9,9);
        yield return Case("borrow-sibling-names", "List<Leaf> a=Build(2); int n=0; foreach(var item in a) n+=item.Value; foreach(var item in a) n+=item.Value; return n;",6,3);
        yield return Case("borrow-source-once", "int n=0; int sum=0; foreach(var item in MakeOnce(ref n)) sum+=item.Value; return sum+n;",4,3);
        yield return Case("borrow-field-source-once", "int n=0; int sum=0; foreach(var item in MakeShelf(ref n).Values) sum+=item.Value; return sum+n;",4,4);
        yield return Case("borrow-view-field-temporary", "int n=0; foreach(ref var item in CollectionsMarshal.AsSpan(MakeShelf(ref n).Values)) item.Value++; return n;",1,4);
        yield return Case("borrow-nll-break", "List<Leaf> a=Build(1); int n=0; foreach(var item in a) { n=item.Value; a.Add(Make(7)); break; } return n+a.Count;",3,3);
        yield return Case("borrow-readonly-parameter", "List<Leaf> a=Build(2); return BorrowFirst(in a)+a.Count;",3,3);
        yield return Case("borrow-list-view-return", "List<Leaf> a=Build(3); int n=0; foreach(ref var item in ListView(ref a).Slice(1)) item.Value+=2; foreach(var item in a) n+=item.Value; return n;",10,4);
        yield return Case("borrow-list-view-after-use", "List<Leaf> a=Build(1); var s=CollectionsMarshal.AsSpan(a); int n=s[0].Value; a.Add(Make(7)); return n+a.Count;",3,3);
        yield return Case("borrow-nested-list-temporary", "int n=0; int sum=0; foreach(var item in MakeShelfList(ref n)[0].Values) sum+=item.Value; return sum+n;",4,5);
        yield return Case("borrow-nested-list-ref", "int n=0; foreach(ref var item in CollectionsMarshal.AsSpan(MakeShelfList(ref n)[0].Values)) { item.Value++; return item.Value+n; } return 0;",3,5);
        yield return Case("borrow-array-view-temporary", "int n=0; foreach(var item in MakeArray(1).AsSpan(1,2)) n+=item.Value; return n;",5,4);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }
    public static string Source(string body) => "using System; using System.Runtime.InteropServices;\n" + IterationCases.Source(body)
        .Replace("public static int Main()", """
            static void ReplaceLeaf(ref Leaf value) { Leaf old=value; value=Make(7); }
            static int BorrowFirst(in List<Leaf> a) { foreach(var item in a) return item.Value; return 0; }
            static Shelf MakeShelf(ref int n) { n++; return new() { Values=Build(2) }; }
            static List<Shelf> MakeShelfList(ref int n) { List<Shelf> a=new(3); a.Add(MakeShelf(ref n)); return a; }
            static Span<Leaf> ListView(ref List<Leaf> a) => CollectionsMarshal.AsSpan(a);
            public static int Main()
            """);
}
