namespace Sharpest.Compiler.Tests;

public static class IntoArrayCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("convert-empty", "List<Leaf> a=new(); Leaf[] b=a.IntoArray(); return b.Length;",0,0);
        yield return Case("convert-empty-reserved", "List<Leaf> a=new(7); Leaf[] b=a.IntoArray(); return b.Length;",0,1);
        yield return Case("convert-full", "List<Leaf> a=Build(2); Leaf[] b=a.IntoArray(); return b.Length+b[0].Value+b[1].Value;",5,3);
        yield return Case("convert-spare", "List<Leaf> a=new(7); a.Add(Make(3)); a.Add(Make(5)); Leaf[] b=a.IntoArray(); return b.Length+b[0].Value+b[1].Value;",10,4);
        yield return Case("convert-grown", "List<Leaf> a=new(1); for(int i=0;i<5;i++) a.Add(Make(i)); Leaf[] b=a.IntoArray(); return b.Length+b[4].Value;",9,10);
        yield return Case("convert-temporary", "Leaf[] b=Build(2).IntoArray(); return b[1].Value;",2,3);
        yield return Case("convert-discard", "Build(2).IntoArray(); return 7;",7,3);
        yield return Case("convert-return", "Leaf[] b=Convert(Build(3)); return b.Length+b[2].Value;",6,4);
        yield return Case("convert-conditional", "bool b=true; Leaf[] a=(b ? Build(1) : Build(3)).IntoArray(); return a.Length+a[0].Value;",2,2);
        yield return Case("convert-reinitialize", "List<Leaf> a=Build(1); Leaf[] b=a.IntoArray(); a=new(); a.Add(Make(7)); return b[0].Value+a[0].Value;",8,4);
        yield return Case("convert-struct-field", "Holder h=new() { Values=Build(2),Tag=7 }; Leaf[] b=h.Values.IntoArray(); return b.Length+h.Tag;",9,3);
        yield return Case("convert-class-field", "Shelf h=new() { Values=Build(1) }; Leaf[] b=h.Values.IntoArray(); h.Values=new(); return b[0].Value+h.Values.Count;",1,3);
        yield return Case("convert-target-field", "ArrayHolder h=new() { Values=Build(2).IntoArray(),Tag=7 }; return h.Values.Length+h.Tag;",9,3);
        yield return Case("convert-overwrite-array", "Leaf[] b=Build(2).IntoArray(); b=Build(1).IntoArray(); return b.Length;",1,5);
        yield return Case("convert-ref-restored", "List<Leaf> a=Build(2); Leaf[] b=TakeAndRestore(ref a); return b[1].Value+a.Count;",2,3);
        yield return Case("convert-ref-return", "List<Leaf> a=Build(1); Leaf[] b=Identity(ref a).IntoArray(); a=new(); return b[0].Value;",1,2);
        yield return Case("convert-last-borrow", "List<Leaf> a=Build(1); ref int r=ref a[0].Value; int n=r; Leaf[] b=a.IntoArray(); return n+b[0].Value;",2,2);
        yield return Case("convert-array-span", "Leaf[] a=Build(2).IntoArray(); Span<Leaf> s=a; s[0].Value=7; return s.Length+a[0].Value;",9,3);
        yield return Case("convert-array-in-call", "return SumArray(Build(3).IntoArray());",6,4);
        yield return Case("convert-array-replace", "Leaf[] a=Build(2).IntoArray(); a[0]=Make(7); return a[0].Value+a[1].Value;",9,4);
        yield return Case("convert-entry-full", "List<Entry> a=new(1); a.Add(MakeEntry(3)); Entry[] b=a.IntoArray(); return b[0].Left.Value+b[0].Right.Value+b[0].Tag;",12,3);
        yield return Case("convert-entry-spare", "List<Entry> a=new(4); a.Add(MakeEntry(3)); Entry[] b=a.IntoArray(); return b[0].Left.Value+b[0].Right.Value+b[0].Tag;",12,4);
        yield return Case("convert-scalars", "List<int> a=new(5); a.Add(3); a.Add(7); int[] b=a.IntoArray(); b[0]++; return b[0]+b[1];",11,2);
        yield return Case("convert-bools", "List<bool> a=new(5); a.Add(true); a.Add(false); bool[] b=a.IntoArray(); return b[0] && !b[1] ? b.Length : 0;",2,2);
        yield return Case("convert-copy-struct", "List<Point> a=new(4); a.Add(new() { X=3,Y=7 }); Point[] b=a.IntoArray(); return b[0].X+b[0].Y;",10,2);
        yield return Case("convert-empty-struct", "List<Empty> a=new(3); a.Add(new()); Empty[] b=a.IntoArray(); return b.Length;",1,2);
        yield return Case("convert-loop-break", "for(int i=0;i<3;i++) { Leaf[] a=Build(1).IntoArray(); if(i==1) break; } return 7;",7,4);
        yield return Case("convert-loop-continue", "int n=0; for(int i=0;i<3;i++) { Leaf[] a=Build(1).IntoArray(); if(i==1) continue; n+=a[0].Value; } return n;",2,6);
        yield return Case("convert-early-return", "List<Leaf> a=new(4); a.Add(Make(7)); return SumArray(a.IntoArray());",7,3);
        yield return Case("convert-nested-list-field", "List<BoxedList> a=new(3); a.Add(new() { Values=Build(2) }); BoxedList[] b=a.IntoArray(); return b[0].Values.Count;",2,6);
        yield return Case("convert-field-evaluated-once", "int n=0; Leaf[] a=GetShelf(ref n).Values.IntoArray(); return n+a[0].Value;",2,3);
        yield return Case("convert-assignment", "List<Leaf> a=Build(1); Leaf[] b=(a=Build(2)).IntoArray(); a=new(); return b[1].Value;",2,5);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }

    public static string Source(string body) => "using System;\n" + ListCases.Source(body)
        .Replace("public static class Program", "public struct Empty {} public struct ArrayHolder { public Leaf[] Values; public int Tag; } public class BoxedList { public List<Leaf> Values; } public static class Program")
        .Replace("public static int Main()", """
            static Leaf[] Convert(List<Leaf> a) => a.IntoArray();
            static Leaf[] TakeAndRestore(ref List<Leaf> a) { Leaf[] b=a.IntoArray(); a=new(); return b; }
            static ref List<Leaf> Identity(ref List<Leaf> a) => ref a;
            static int SumArray(in Leaf[] a) { int n=0; for(int i=0;i<a.Length;i++) n+=a[i].Value; return n; }
            static Shelf GetShelf(ref int n) { n++; return new() { Values=Build(1) }; }
            public static int Main()
            """);

    // Only the C# value oracle uses this adapter. Ownership and resource costs are
    // checked independently by Sharpest's HIR and observed native allocations.
    public const string CSharpAdapter = """
        public static class ConversionReference
        {
            public static T[] IntoArray<T>(this System.Collections.Generic.List<T> values) => values.ToArray();
        }
        """;
}
