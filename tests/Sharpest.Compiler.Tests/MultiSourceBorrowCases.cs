namespace Sharpest.Compiler.Tests;

public static class MultiSourceBorrowCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("select-first", "int a=1; int b=7; ref int r=ref Select(ref a,ref b,true); r=9; return a+b;", 16);
        yield return Case("select-second", "int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); r=9; return a+b;", 10);
        yield return Case("select-fields", "Pair p=new() { X=1,Y=7,Tag=3 }; ref int r=ref Field(ref p,false); p.Tag=4; r=9; return p.X+p.Y+p.Tag;", 14);
        yield return Case("select-field-aliases", "Pair p=new() { X=1,Y=7 }; Aliases(ref p,true)++; return p.X+p.Y;", 9);
        yield return Case("select-parent", "int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref Select(ref p,ref q,false); r++; p++; q++; return a+b;", 11);
        yield return Case("select-nested", "int a=1; int b=7; int c=11; ref int r=ref Select(ref Select(ref a,ref b,false),ref c,true); r++; return a+b+c;", 20);
        yield return Case("select-single-forward", "int a=1; int b=7; ref int r=ref One(ref Select(ref a,ref b,false)); r++; return a+b;", 9);
        yield return Case("select-swapped", "int a=1; int b=7; Forward(ref a,ref b,false)++; return a+b;", 9);
        yield return Case("select-recursive", "int a=1; int b=7; Recursive(ref a,ref b,3)++; return a+b;", 9);
        yield return Case("select-evaluated-once", "int a=1; int b=7; int n=0; Select(ref a,ref b,Next(ref n))+=3; return a+b+n;", 12);
        yield return Case("select-loop-last-use", "int a=1; int b=7; for(int i=0;i<3;i++) { ref int r=ref Select(ref a,ref b,i==0); r++; } a++; b++; return a+b;", 13);
        yield return Case("select-shared-overlap", "int a=7; ref readonly int r=ref Frozen(in a,in a,true); return r+a;", 14);
        yield return Case("select-shared-parent", "int a=1; int b=7; ref readonly int p=ref a; ref readonly int q=ref b; ref readonly int r=ref Frozen(in p,in q,false); return r+p+q;", 15);
        yield return Case("select-class-fields", "Node a=Make(1); Node b=Make(7); ref Node r=ref Nodes(ref a,ref b,false); r.Value++; return a.Value+b.Value;", 9, 2);
        yield return Case("select-class-replace", "Node a=Make(1); Node b=Make(7); Nodes(ref a,ref b,false)=Make(11); return a.Value+b.Value;", 12, 3);
        yield return Case("select-class-move", "Node a=Make(1); Node b=Make(7); Node c=Nodes(ref a,ref b,false); return c.Value;", 7, 2);
        yield return Case("select-class-move-restore", "Node a=Make(1); Node b=Make(7); Node c=Nodes(ref a,ref b,true); a=Make(11); b=Make(13); return c.Value+a.Value+b.Value;", 25, 4);
        yield return Case("select-class-shared", "Node a=Make(1); Node b=Make(7); ref readonly Node r=ref FrozenNodes(in a,in b,false); return r.Value+a.Value+b.Value;", 15, 2);
        yield return Case("select-class-field-shared", "Node a=Make(1); Node b=Make(7); return FrozenFields(in a,in b,false);", 7, 2);
        yield return Case("select-handle-and-field", "Node a=Make(1); Holder h=new() { Child=Make(7),Tag=3 }; ref readonly Node r=ref Mixed(in a,in h,false); return r.Value+a.Value+h.Tag;", 11, 3);
        yield return Case("select-array-handles", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; ref readonly int[] r=ref Arrays(in a,in b,false); return r[1]+a[0];", 9, 2);
        yield return Case("select-list-handles", "List<int> a=new(); a.Add(1); List<int> b=new(); b.Add(7); ref readonly List<int> r=ref Lists(in a,in b,false); return r[0]+a[0];", 8, 2);
        yield return Case("select-span", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=Views(a,b,false); r[0]++; return a[0]+b[1];", 10, 2);
        yield return Case("select-span-parent", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; Span<int> p=a; Span<int> q=b; var r=Views(p,q,true); r[0]++; return a[0]+b[1];", 10, 2);
        yield return Case("select-span-nested", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; int[] c=new[] { 11,12 }; var r=Views(Views(a,b,false),c,true); r[0]++; return a[0]+b[1]+c[0];", 21, 3);
        yield return Case("select-span-readonly", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=ReadViews(a,b,false); return r[0]+a[0]+b[0];", 16, 2);
        yield return Case("select-array-views", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; var r=ArrayViews(in a,in b,false); return r[0]+a[0]+b[0];", 15, 2);
        yield return Case("select-owned-spans", "Node[] a=new[] { Make(1),Make(2) }; Node[] b=new[] { Make(7),Make(8) }; var r=OwnedViews(a,b,false); r[0]=Make(11); return a[0].Value+b[0].Value;", 12, 7);
        yield return Case("select-discard", "Node a=Make(1); Node b=Make(7); Nodes(ref a,ref b,false); return a.Value+b.Value;", 8, 2);
        yield return Case("select-owned-shared-overlap", "Node a=Make(7); ref readonly Node r=ref FrozenNodes(in a,in a,true); return r.Value+a.Value;", 14, 1);
        yield return Case("select-signed-load", "int a=7; int b=-7; ref int r=ref Select(ref a,ref b,false); return r%3+128;", 127);
        yield return Case("select-signed-store", "int a=7; int b=7; Select(ref a,ref b,false)=-7; return b%3+128;", 127);
        yield return Case("select-signed-call", "int a=7; int b=7; Set(ref Select(ref a,ref b,false)); return b%3+128;", 127);
        yield return Case("select-two-phase-parent", "int a=1; int b=7; ref int r=ref Select(ref a,ref b,false); Add(ref r,r); return a+b;", 15);
        yield return Case("select-out", "int a=1; int b=7; Output(out Select(ref a,ref b,false)); return a+b;", 12);
        yield return Case("select-span-fields", "Node[] a=new[] { Make(1) }; Node[] b=new[] { Make(7) }; var s=OwnedViews(a,b,true); ref Node r=ref s[0]; r.Value++; return a[0].Value+b[0].Value;", 9, 4);
        yield return Case("select-mixed-element-replace", "Node a=Make(1); Node[] b=new[] { Make(7) }; Nodes(ref a,ref b[0],false)=Make(11); return a.Value+b[0].Value;", 12, 4);
        yield return Case("select-mixed-element-fields", "Node a=Make(1); Node[] b=new[] { Make(7) }; Nodes(ref a,ref b[0],false).Value++; return a.Value+b[0].Value;", 9, 3);
    }

    public static IEnumerable<(string Source, string[] Events)> ResourceTraces()
    {
        // Hand-written byte/identity traces; equal-sized objects and buffers must remain distinct.
        var allocated = new Dictionary<string, string[]> {
            ["select-class-fields"] = ["a1:4","a2:4","d2","d1"],
            ["select-class-replace"] = ["a1:4","a2:4","a3:4","d2","d3","d1"],
            ["select-class-move"] = ["a1:4","a2:4","d2","d1"],
            ["select-class-move-restore"] = ["a1:4","a2:4","a3:4","a4:4","d2","d1","d4","d3"],
            ["select-class-shared"] = ["a1:4","a2:4","d2","d1"],
            ["select-class-field-shared"] = ["a1:4","a2:4","d2","d1"],
            ["select-handle-and-field"] = ["a1:4","a2:16","a3:4","d3","d2","d1"],
            ["select-array-handles"] = ["a1:8","a2:8","d2","d1"],
            ["select-list-handles"] = ["a1:16","a2:16","d2","d1"],
            ["select-span"] = ["a1:8","a2:8","d2","d1"],
            ["select-span-parent"] = ["a1:8","a2:8","d2","d1"],
            ["select-span-nested"] = ["a1:8","a2:8","a3:8","d3","d2","d1"],
            ["select-span-readonly"] = ["a1:8","a2:8","d2","d1"],
            ["select-array-views"] = ["a1:8","a2:8","d2","d1"],
            ["select-owned-spans"] = ["a1:16","a2:4","a3:4","a4:16","a5:4","a6:4","a7:4","d5","d7","d6","d4","d2","d3","d1"],
            ["select-discard"] = ["a1:4","a2:4","d2","d1"],
            ["select-owned-shared-overlap"] = ["a1:4","d1"],
            ["select-span-fields"] = ["a1:8","a2:4","a3:8","a4:4","d4","d3","d2","d1"],
            ["select-mixed-element-replace"] = ["a1:4","a2:8","a3:4","a4:4","d3","d4","d2","d1"],
            ["select-mixed-element-fields"] = ["a1:4","a2:8","a3:4","d3","d2","d1"]
        };
        foreach (var test in All())
            yield return ((string)test[1], (int)test[3] == 0 ? [] : allocated[(string)test[0]]);
    }

    private static object[] Case(string name, string body, int expected, int allocations = 0) => [name, Source(body), expected, allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var test in All()) foreach (var optimize in new[] { false, true }) yield return [.. test, optimize];
    }

    public static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        struct Pair { public int X; public int Y; public int Tag; }
        class Node { public int Value; }
        class Holder { public Node Child; public int Tag; }
        static class Program
        {
            static Node Make(int n) => new() { Value=n };
            static ref int Select(ref int a,ref int b,bool choose) { if(choose) return ref a; return ref b; }
            static ref int Field(ref Pair p,bool choose) { if(choose) return ref p.X; return ref p.Y; }
            static ref int Aliases(ref Pair p,bool choose) { ref int x=ref p.X; ref int y=ref p.Y; if(choose) return ref x; return ref y; }
            static ref int One(ref int a) => ref a;
            static ref int Forward(ref int a,ref int b,bool choose) => ref Select(ref b,ref a,choose);
            static ref int Recursive(ref int a,ref int b,int n) { if(n<=0) return ref a; return ref Recursive(ref b,ref a,n-1); }
            static bool Next(ref int n) { n++; return n==1; }
            static void Set(ref int n) { n=-7; }
            static void Add(ref int n,int value) { n+=value; }
            static void Output(out int n) { n=11; }
            static ref readonly int Frozen(in int a,in int b,bool choose) { if(choose) return ref a; return ref b; }
            static ref Node Nodes(ref Node a,ref Node b,bool choose) { if(choose) return ref a; return ref b; }
            static ref readonly Node FrozenNodes(in Node a,in Node b,bool choose) { if(choose) return ref a; return ref b; }
            static ref readonly int FrozenFields(in Node a,in Node b,bool choose) { if(choose) return ref a.Value; return ref b.Value; }
            static ref readonly Node Mixed(in Node a,in Holder b,bool choose) { if(choose) return ref a; return ref b.Child; }
            static ref readonly int[] Arrays(in int[] a,in int[] b,bool choose) { if(choose) return ref a; return ref b; }
            static ref readonly List<int> Lists(in List<int> a,in List<int> b,bool choose) { if(choose) return ref a; return ref b; }
            static Span<int> Views(Span<int> a,Span<int> b,bool choose) { if(choose) return a; return b.Slice(1); }
            static ReadOnlySpan<int> ReadViews(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool choose) { if(choose) return a; return b.Slice(1); }
            static ReadOnlySpan<int> ArrayViews(in int[] a,in int[] b,bool choose) { if(choose) return a; return b; }
            static Span<Node> OwnedViews(Span<Node> a,Span<Node> b,bool choose) { if(choose) return a; return b; }
            public static int Main()
        """ + " { " + body + " } }";
}
