namespace Sharpest.Compiler.Tests;

public static class BorrowRestorationCases
{
    private static readonly (string Name,string Body,int Expected,int Allocations,string[] Events)[] Cases =
    [
        ("restore-call-first", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,true); Node old=r; r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d1","d2","d3"]),
        ("restore-call-second", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-conditional-first", "Node a=Make(1); Node b=Make(7); ref Node r=ref(true?ref a:ref b); Node old=r; r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d1","d2","d3"]),
        ("restore-conditional-second", "Node a=Make(1); Node b=Make(7); ref Node r=ref(false?ref a:ref b); Node old=r; r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-owned-fields", "Owned a=new() { Left=Make(1),Right=Make(3) }; Owned b=new() { Left=Make(7),Right=Make(9) }; ref Node r=ref Choose(ref a.Left,ref b.Right,false); Node old=r; r=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, 5, ["a1:4","a2:4","a3:4","a4:4","a5:4","d4","d3","d5","d1","d2"]),
        ("restore-owned-struct", "Owned a=new() { Left=Make(1),Right=Make(3) }; Owned b=new() { Left=Make(7),Right=Make(9) }; ref Owned r=ref(true?ref a:ref b); Owned old=r; r=new() { Left=Make(11),Right=Make(13) }; return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Left.Value+old.Right.Value;", 44, 6, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d1","d2","d3","d4","d5","d6"]),
        ("restore-array-handles", "int[] a={ 1,3 }; int[] b={ 7,9 }; ref int[] r=ref(false?ref a:ref b); int[] old=r; r=new[] { 11,13 }; return a[0]+b[0]+old[0];", 19, 3, ["a1:8","a2:8","a3:8","d2","d3","d1"]),
        ("restore-list-handles", "List<int> a=new(1); a.Add(1); List<int> b=new(1); b.Add(7); ref List<int> r=ref(false?ref a:ref b); List<int> old=r; r=new(1); r.Add(11); return a[0]+b[0]+old[0];", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-branch-after-take", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; if(Flag()) { int n=3; } else { int n=9; } r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-each-branch", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; if(Flag()) r=Make(11); else r=Make(13); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-loop", "Node a=Make(1); Node b=Make(7); int sum=0; for(int i=0;i<3;i++) { ref Node r=ref Choose(ref a,ref b,(i&1)==0); Node old=r; r=Make(i+11); sum+=old.Value; } return sum+a.Value+b.Value;", 44, 5, ["a1:4","a2:4","a3:4","d1","a4:4","d2","a5:4","d3","d4","d5"]),
        ("restore-repeat", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r=Make(11); Node later=r; r=Make(13); return a.Value+b.Value+old.Value+later.Value;", 32, 4, ["a1:4","a2:4","a3:4","a4:4","d3","d2","d4","d1"]),
        ("restore-parent-aliases", "Node a=Make(1); Node b=Make(7); ref Node p=ref a; ref Node q=ref b; ref Node r=ref Choose(ref p,ref q,false); Node old=r; r=Make(11); p.Value++; q.Value++; return a.Value+b.Value+old.Value;", 21, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-three-candidates", "Node a=Make(1); Node b=Make(7); Node c=Make(9); ref Node r=ref(false?ref a:ref Choose(ref b,ref c,false)); Node old=r; r=Make(11); return a.Value+b.Value+c.Value+old.Value;", 28, 4, ["a1:4","a2:4","a3:4","a4:4","d3","d4","d2","d1"]),
        ("restore-borrowed-parameters", "Node a=Make(1); Node b=Make(7); Restore(ref a,ref b,false); return a.Value+b.Value;", 12, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-move-back", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old=r; r=old; return a.Value+b.Value;", 8, 2, ["a1:4","a2:4","d2","d1"]),
        ("restore-disjoint-fields-one-owner", "Owned p=new() { Left=Make(1),Right=Make(7) }; ref Node r=ref Choose(ref p.Left,ref p.Right,false); Node old=r; r=Make(11); return p.Left.Value+p.Right.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d1","d3"]),
        ("restore-return-selected-reference", "Node a=Make(1); Node b=Make(7); int value=Repair(ref a,ref b,false).Value; return value+a.Value+b.Value;", 23, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-take-on-both-paths", "Node a=Make(1); Node b=Make(7); ref Node r=ref Choose(ref a,ref b,false); Node old; if(Flag()) old=r; else old=r; r=Make(11); return a.Value+b.Value+old.Value;", 19, 3, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("restore-selector-value-changes", "Node a=Make(1); Node b=Make(7); bool pick=Flag(); ref Node r=ref Choose(ref a,ref b,pick); Node old=r; pick=!pick; r=Make(11); return a.Value+b.Value+old.Value+(pick?1:0);", 19, 3, ["a1:4","a2:4","a3:4","d1","d2","d3"]),
    ];

    public static IEnumerable<object[]> All()
    {
        foreach (var test in Cases) yield return [test.Name,Source(test.Body),test.Expected,test.Allocations];
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach (var test in Cases) yield return (Source(test.Body),test.Events);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var test in All()) foreach (var optimize in new[] { false, true }) yield return [.. test, optimize];
    }

    public static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        class Node { public int Value; }
        struct Owned { public Node Left; public Node Right; }
        static class Program {
            static Node Make(int n) => new() { Value=n };
            static bool Flag() => true;
            static ref Node Choose(ref Node a,ref Node b,bool choose) => ref(choose?ref a:ref b);
            static void Restore(ref Node a,ref Node b,bool choose) {
                ref Node r=ref Choose(ref a,ref b,choose); Node old=r; r=Make(11);
            }
            static ref Node Repair(ref Node a,ref Node b,bool choose) {
                ref Node r=ref Choose(ref a,ref b,choose); Node old=r; r=Make(11); return ref r;
            }
            public static int Main() { BODY }
        }
        """.Replace("BODY",body);
}
