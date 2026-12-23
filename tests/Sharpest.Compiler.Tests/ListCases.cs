namespace Sharpest.Compiler.Tests;

public static class ListCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("list-empty", "List<Leaf> a=new(); return a.Count+a.Capacity;",0,0);
        yield return Case("list-reserved-empty", "int n=3; List<Leaf> a=new(n); return a.Count+a.Capacity;",3,1);
        yield return Case("list-prefix", "List<Leaf> a=new(5); a.Add(Make(7)); return a.Count+a[0].Value;",8,2);
        yield return Case("list-grow-empty", "List<Leaf> a=new(); a.Add(Make(7)); return a.Count+a.Capacity+a[0].Value;",12,2);
        yield return Case("list-grow", "List<Leaf> a=new(1); for(int i=0;i<5;i++) a.Add(Make(i)); return a.Count+a.Capacity+Sum(in a);",23,6);
        yield return Case("list-default-grow", "List<Leaf> a=new(); for(int i=0;i<9;i++) a.Add(Make(i)); return a.Count+a.Capacity+Sum(in a);",61,10);
        yield return Case("list-runtime-prefix", "return BuildUntil(7,3);",6,4);
        yield return Case("list-runtime-none", "return BuildUntil(7,0);",0,1);
        yield return Case("list-runtime-full", "return BuildUntil(3,3);",6,4);
        yield return Case("list-move", "List<Leaf> a=Build(2); List<Leaf> b=a; return b[1].Value;",2,3);
        yield return Case("list-pass", "List<Leaf> a=Pass(Build(2)); return Sum(in a);",3,3);
        yield return Case("list-self-move", "List<Leaf> a=Build(2); a=a; return a.Count;",2,3);
        yield return Case("list-overwrite", "List<Leaf> a=Build(2); a=Build(1); return a.Count;",1,5);
        yield return Case("list-replace", "List<Leaf> a=Build(2); a[0]=Make(7); return Sum(in a);",9,4);
        yield return Case("list-object-field", "List<Leaf> a=Build(2); a[0].Value=7; return a[0].Value;",7,3);
        yield return Case("list-add-snapshot", "List<Leaf> a=Build(2); a.Add(Make(a[0].Value+a.Count)); return Sum(in a);",6,4);
        yield return Case("list-add-count", "List<int> a=new(); a.Add(a.Count); a.Add(a.Capacity); return a[0]+a[1];",4,1);
        yield return Case("list-ref-call", "List<Leaf> a=Build(1); Append(ref a,7); return a[1].Value;",7,3);
        yield return Case("list-owner-field", "Shelf h=new() { Values=Build(2) }; h.Values.Add(Make(7)); return h.Values.Count;",3,5);
        yield return Case("list-field-move", "Shelf h=new() { Values=Build(1) }; List<Leaf> a=h.Values; h.Values=new(); return a[0].Value;",1,3);
        yield return Case("list-struct-field", "Holder h=new() { Values=Build(2),Tag=7 }; return h.Values.Count+h.Tag;",9,3);
        yield return Case("list-incomplete-struct", "Holder h; h.Values=new(2); h.Values.Add(Make(7)); h.Tag=1; return h.Values[0].Value+h.Tag;",8,2);
        yield return Case("list-conditional", "bool b=true; List<Leaf> a=b ? Build(2) : Build(3); return a.Count;",2,3);
        yield return Case("list-break", "List<Leaf> a=new(8); for(int i=0;i<8;i++) { if(i==3) break; a.Add(Make(i)); } return a.Count;",3,4);
        yield return Case("list-continue", "List<Leaf> a=new(8); for(int i=0;i<8;i++) { if((i&1)==0) continue; a.Add(Make(i)); } return Sum(in a);",16,5);
        yield return Case("list-scope", "int n=0; for(int i=0;i<3;i++) { List<Leaf> a=new(2); a.Add(Make(i)); n+=a[0].Value; } return n;",3,6);
        yield return Case("list-temporary-read", "return Read(Build(2)[1]);",2,3);
        yield return Case("list-temporary-add", "Build(1).Add(Make(7)); return 0;",0,3);
        yield return Case("list-inline-owned", "List<Entry> a=new(1); a.Add(MakeEntry(1)); a.Add(MakeEntry(7)); return a[0].Left.Value+a[1].Right.Value+a.Count;",11,5);
        yield return Case("list-replace-owned-struct", "List<Entry> a=new(2); a.Add(MakeEntry(1)); a[0]=MakeEntry(7); return a[0].Tag;",9,5);
        yield return Case("list-copy-struct", "List<Point> a=new(1); a.Add(new() { X=7,Y=8 }); a.Add(new() { X=9,Y=10 }); return a[0].X+a[1].Y;",17,1);
        yield return Case("list-bool", "List<bool> a=new(1); a.Add(true); a.Add(false); return a[0] && !a[1] ? a.Count : 0;",2,1);
        yield return Case("list-index-once", "List<Leaf> a=Build(2); int i=0; a[Next(ref i)]=Make(7); return a[0].Value+i;",8,4);
        yield return Case("list-qualified", "System.Collections.Generic.List<Leaf> a=new System.Collections.Generic.List<Leaf>(2); a.Add(Make(7)); return a[0].Value;",7,2);
        yield return Case("list-recursive", "Tree t=new() { Value=1,Children=new(2) }; t.Children.Add(new() { Value=7,Children=new() }); return t.Children[0].Value;",7,3);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }
    public static string Source(string body) => """
        using System.Collections.Generic;
        public class Leaf { public int Value; }
        public struct Point { public int X; public int Y; }
        public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
        public class Shelf { public List<Leaf> Values; }
        public struct Holder { public List<Leaf> Values; public int Tag; }
        public class Tree { public int Value; public List<Tree> Children; }
        public static class Program
        {
            static Leaf Make(int n) => new() { Value=n };
            static Entry MakeEntry(int n) => new() { Left=Make(n),Right=Make(n+1),Tag=n+2 };
            static List<Leaf> Build(int n) { List<Leaf> a=new(n); for(int i=0;i<n;i++) a.Add(Make(i+1)); return a; }
            static int BuildUntil(int n,int stop) { List<Leaf> a=new(n); for(int i=0;i<n;i++) { if(i==stop) return Sum(in a); a.Add(Make(i+1)); } return Sum(in a); }
            static int Sum(in List<Leaf> a) { int n=0; for(int i=0;i<a.Count;i++) n+=a[i].Value; return n; }
            static List<Leaf> Pass(List<Leaf> a) => a;
            static void Append(ref List<Leaf> a,int n) { a.Add(Make(n)); }
            static int Read(in Leaf value) => value.Value;
            static int Next(ref int n) { int old=n; n++; return old; }
            public static int Main()
        """ + " { " + body + " } }";
}
