namespace Sharpest.Compiler.Tests;

public static class IterationCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("iterate-list-full", "int n=0; foreach(Leaf item in Build(3).IntoIter()) n+=item.Value; return n;",6,4);
        yield return Case("iterate-list-empty", "List<Leaf> a=new(); foreach(var item in a.IntoIter()) return 1; return 0;",0,0);
        yield return Case("iterate-reserved-empty", "List<Leaf> a=new(5); foreach(var item in a.IntoIter()) return 1; return 0;",0,1);
        yield return Case("iterate-list-spare", "List<Leaf> a=new(5); a.Add(Make(3)); a.Add(Make(7)); int n=0; foreach(var item in a.IntoIter()) n+=item.Value; return n;",10,3);
        yield return Case("iterate-array", "Leaf[] a=MakeArray(3); int n=0; foreach(var item in a.IntoIter()) n+=item.Value; return n;",12,4);
        yield return Case("iterate-array-empty", "Leaf[] a=new Leaf[0]; foreach(var item in a.IntoIter()) return 1; return 0;",0,0);
        yield return Case("iterate-array-temporary", "int n=0; foreach(var item in MakeArray(3).IntoIter()) n+=item.Value; return n;",12,4);
        yield return Case("iterate-break", "int n=0; foreach(var item in Build(4).IntoIter()) { n+=item.Value; if(item.Value==2) break; } return n;",3,5);
        yield return Case("iterate-continue", "int n=0; foreach(var item in Build(3).IntoIter()) { if(item.Value==2) continue; n+=item.Value; } return n;",4,4);
        yield return Case("iterate-return-element", "Leaf a=First(Build(3).IntoIter()); return a.Value;",1,4);
        yield return Case("iterate-return-scalar", "return ReadFirst(Build(3).IntoIter());",1,4);
        yield return Case("iterate-move-current", "int n=0; foreach(var item in Build(3).IntoIter()) n+=Take(item); return n;",6,4);
        yield return Case("iterate-replace-outer", "Leaf last=Make(7); foreach(var item in Build(3).IntoIter()) last=item; return last.Value;",3,5);
        yield return Case("iterate-class-payload", "int n=0; foreach(var item in Build(2).IntoIter()) { item.Value++; n+=item.Value; } return n;",5,3);
        yield return Case("iterate-payload-ref", "int n=0; foreach(var item in Build(2).IntoIter()) { ref int r=ref item.Value; r+=2; n+=r; } return n;",7,3);
        yield return Case("iterate-entry-partial-move", "List<Entry> a=new(4); a.Add(MakeEntry(1)); a.Add(MakeEntry(7)); int n=0; foreach(var item in a.IntoIter()) n+=Take(item.Left)+item.Right.Value+item.Tag; return n;",30,5);
        yield return Case("iterate-entry-class-field", "List<Entry> a=new(1); a.Add(MakeEntry(3)); int n=0; foreach(var item in a.IntoIter()) { item.Left.Value++; n=item.Left.Value; } return n;",4,3);
        yield return Case("iterate-entry-copy-out", "List<Entry> a=new(1); a.Add(MakeEntry(3)); int n=0; foreach(var item in a.IntoIter()) { Entry moved=item; moved.Tag++; n=moved.Tag; } return n;",6,3);
        yield return Case("iterate-int", "int[] a={ 1,3,7 }; int n=0; foreach(int item in a.IntoIter()) n+=item; return n;",11,1);
        yield return Case("iterate-bool", "List<bool> a=new(5); a.Add(true); a.Add(false); int n=0; foreach(bool item in a.IntoIter()) { if(item) n++; } return n;",1,1);
        yield return Case("iterate-copy-struct", "Point[] a={ new() { X=3,Y=7 } }; int n=0; foreach(var item in a.IntoIter()) { Point copy=item; copy.X++; n=copy.X+copy.Y; } return n;",11,1);
        yield return Case("iterate-empty-struct", "List<Empty> a=new(3); a.Add(new()); int n=0; foreach(var item in a.IntoIter()) n++; return n;",1,0);
        yield return Case("iterate-stored", "OwnedIterator<Leaf> it=Build(2).IntoIter(); int n=0; foreach(var item in it) n+=item.Value; return n;",3,3);
        yield return Case("iterate-qualified", "Sharpest.Collections.OwnedIterator<Leaf> it=Build(1).IntoIter(); return SumIter(it);",1,2);
        yield return Case("iterate-unconsumed-drop", "var it=Build(3).IntoIter(); return 7;",7,4);
        yield return Case("iterate-discard", "Build(3).IntoIter(); return 7;",7,4);
        yield return Case("iterate-move", "var it=Build(2).IntoIter(); var moved=it; return SumIter(moved);",3,3);
        yield return Case("iterate-self-move", "var it=Build(2).IntoIter(); it=it; return SumIter(it);",3,3);
        yield return Case("iterate-overwrite", "var it=Build(2).IntoIter(); it=Build(1).IntoIter(); return SumIter(it);",1,5);
        yield return Case("iterate-return-iterator", "return SumIter(GetIterator(3));",6,4);
        yield return Case("iterate-pass-iterator", "return SumIter(PassIterator(GetIterator(3)));",6,4);
        yield return Case("iterate-class-field-owner", "IteratorShelf h=new() { Values=GetIterator(3) }; return 7;",7,5);
        yield return Case("iterate-class-field-consume", "IteratorShelf h=new() { Values=GetIterator(2) }; int n=0; foreach(var item in h.Values) n+=item.Value; return n;",3,4);
        yield return Case("iterate-struct-field", "IteratorHolder h=new() { Values=GetIterator(2),Tag=7 }; int n=0; foreach(var item in h.Values) n+=item.Value; return n+h.Tag;",10,3);
        yield return Case("iterate-ref-restored", "var it=GetIterator(2); var old=Exchange(ref it,GetIterator(1)); return SumIter(old)+SumIter(it);",4,5);
        yield return Case("iterate-ref-return", "var it=GetIterator(2); int n=0; foreach(var item in IdentityIter(ref it)) n+=item.Value; it=GetIterator(0); return n;",3,3);
        yield return Case("iterate-in-borrow-ended", "var it=GetIterator(2); int n=Peek(in it); return n+SumIter(it);",10,3);
        yield return Case("iterate-source-reinitialized", "List<Leaf> a=Build(2); var it=a.IntoIter(); a=new(); a.Add(Make(7)); return SumIter(it)+a[0].Value;",10,5);
        yield return Case("iterate-last-borrow", "List<Leaf> a=Build(2); ref int r=ref a[0].Value; int n=r; return n+SumIter(a.IntoIter());",4,3);
        yield return Case("iterate-nested", "int n=0; foreach(var outer in Build(2).IntoIter()) { foreach(var inner in Build(3).IntoIter()) { n+=outer.Value*inner.Value; if(inner.Value==2) break; } } return n;",9,11);
        yield return Case("iterate-break-inner-loop", "int n=0; foreach(var item in Build(2).IntoIter()) { for(int i=0;i<3;i++) { n+=item.Value; break; } } return n;",3,3);
        yield return Case("iterate-continue-outer-loop", "int n=0; for(int i=0;i<3;i++) { foreach(var item in Build(2).IntoIter()) { if(item.Value==1) continue; n+=item.Value; } } return n;",6,9);
        yield return Case("iterate-conditional", "bool b=true; var it=b ? GetIterator(1) : GetIterator(3); return SumIter(it);",1,2);
        yield return Case("iterate-source-evaluated-once", "int n=0; int sum=0; foreach(var item in MakeOnce(ref n).IntoIter()) sum+=item.Value; return sum+n;",4,3);
        yield return Case("iterate-owner-current-temp", "int n=0; foreach(var item in Build(2).IntoIter()) { Take(Make(item.Value)); n+=item.Value; } return n;",3,5);
        yield return Case("iterate-array-conversion", "List<Leaf> a=new(5); a.Add(Make(7)); int n=0; foreach(var item in a.IntoArray().IntoIter()) n+=item.Value; return n;",7,2);
        yield return Case("iterate-nested-owned-iterator", "List<IteratorShelf> a=new(2); a.Add(new() { Values=GetIterator(2) }); int n=0; foreach(var shelf in a.IntoIter()) n+=SumIter(shelf.Values); return n;",3,5);
        yield return Case("iterate-ref-consume-restored", "var it=GetIterator(2); int n=ConsumeAndRestore(ref it); return n+SumIter(it);",3,3);
        yield return Case("iterate-sibling-scopes", "int n=0; foreach(var item in Build(1).IntoIter()) n+=item.Value; foreach(var item in Build(2).IntoIter()) n+=item.Value; return n;",4,5);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }

    public static string Source(string body) => "using Sharpest.Collections;\n" + ListCases.Source(body)
        .Replace("public static class Program", "public struct Empty {} public class IteratorShelf { public OwnedIterator<Leaf> Values; } public struct IteratorHolder { public OwnedIterator<Leaf> Values; public int Tag; } public static class Program")
        .Replace("public static int Main()", """
            static Leaf[] MakeArray(int n) => new Leaf[] { Make(n),Make(n+1),Make(n+2) };
            static int Take(Leaf value) => value.Value;
            static OwnedIterator<Leaf> GetIterator(int n) => Build(n).IntoIter();
            static OwnedIterator<Leaf> PassIterator(OwnedIterator<Leaf> it) => it;
            static int SumIter(OwnedIterator<Leaf> it) { int n=0; foreach(var item in it) n+=item.Value; return n; }
            static Leaf First(OwnedIterator<Leaf> it) { foreach(var item in it) return item; return Make(0); }
            static int ReadFirst(OwnedIterator<Leaf> it) { foreach(var item in it) return item.Value; return 0; }
            static OwnedIterator<Leaf> Exchange(ref OwnedIterator<Leaf> it,OwnedIterator<Leaf> value) { var old=it; it=value; return old; }
            static ref OwnedIterator<Leaf> IdentityIter(ref OwnedIterator<Leaf> it) => ref it;
            static int Peek(in OwnedIterator<Leaf> it) => 7;
            static int ConsumeAndRestore(ref OwnedIterator<Leaf> it) { int n=0; foreach(var item in it) n+=item.Value; it=GetIterator(0); return n; }
            static List<Leaf> MakeOnce(ref int n) { n++; return Build(2); }
            public static int Main()
            """);

    // Managed IEnumerable is used only to compare positive programs' values.
    // Sharpest uses its own owned iterator, lowering, and allocation/drop model.
    public const string CSharpAdapter = IntoArrayCases.CSharpAdapter + """
        namespace Sharpest.Collections
        {
            public sealed class OwnedIterator<T> : System.Collections.Generic.IEnumerable<T>
            {
                private readonly System.Collections.Generic.IEnumerable<T> values;
                public OwnedIterator(System.Collections.Generic.IEnumerable<T> source) { values=source; }
                public System.Collections.Generic.IEnumerator<T> GetEnumerator() => values.GetEnumerator();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
        }
        public static class IterationReference
        {
            public static Sharpest.Collections.OwnedIterator<T> IntoIter<T>(this T[] values) => new(values);
            public static Sharpest.Collections.OwnedIterator<T> IntoIter<T>(this System.Collections.Generic.List<T> values) => new(values);
        }
        """;
}
