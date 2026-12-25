namespace Sharpest.Compiler.Tests;

public static class BorrowProjectionCases
{
    private static readonly (string Name,string Body,int Expected,string[] Events)[] Cases =
    [
        ("project-field-first", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,true); Node old=r.Left; r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, ["a1:4","a2:4","a3:4","a4:4","a5:4","d1","d3","d4","d5","d2"]),
        ("project-field-second", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, ["a1:4","a2:4","a3:4","a4:4","a5:4","d3","d5","d4","d1","d2"]),
        ("project-class-first", "Box a=NewBox(1); Box b=NewBox(7); ref Box r=ref(true?ref a:ref b); Node old=r.Left; r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, ["a1:16","a2:4","a3:4","a4:16","a5:4","a6:4","a7:4","d2","d5","d6","d4","d7","d3","d1"]),
        ("project-class-second", "Box a=NewBox(1); Box b=NewBox(7); ref Box r=ref(false?ref a:ref b); Node old=r.Left; r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, ["a1:16","a2:4","a3:4","a4:16","a5:4","a6:4","a7:4","d5","d7","d6","d4","d2","d3","d1"]),
        ("project-rebuild-whole", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Pair old=r; r.Left=Make(11); r.Right=Make(13); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Left.Value+old.Right.Value;", 44, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d3","d4","d5","d6","d1","d2"]),
        ("project-rebuild-one-field", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,true); Pair old=r; r.Left=Make(11); return a.Left.Value+b.Left.Value+old.Left.Value+old.Right.Value;", 22, ["a1:4","a2:4","a3:4","a4:4","a5:4","d1","d2","d3","d4","d5"]),
        ("project-two-moved-fields", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node left=r.Left; Node right=r.Right; r.Right=Make(13); r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+left.Value+right.Value;", 44, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d4","d3","d6","d5","d1","d2"]),
        ("project-nested-rebuild-copy-field", "Nested a=new() { Data=NewPair(1),Tag=5 }; Nested b=new() { Data=NewPair(7),Tag=6 }; ref Nested r=ref(false?ref a:ref b); Nested old=r; r.Data.Left=Make(11); r.Data.Right=Make(13); r.Tag=10; int tag=r.Tag; return a.Data.Left.Value+b.Data.Left.Value+old.Data.Left.Value+tag;", 29, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d3","d4","d5","d6","d1","d2"]),
        ("project-deep-class-field", "Wrapper a=new() { Child=NewBox(1) }; Wrapper b=new() { Child=NewBox(7) }; ref Wrapper r=ref(false?ref a:ref b); Node old=r.Child.Left; r.Child.Left=Make(11); return a.Child.Left.Value+a.Child.Right.Value+b.Child.Left.Value+b.Child.Right.Value+old.Value;", 31, ["a1:8","a2:16","a3:4","a4:4","a5:8","a6:16","a7:4","a8:4","a9:4","d7","d9","d8","d6","d5","d3","d4","d2","d1"]),
        ("project-both-branch-writes", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; if(Flag()) r.Left=Make(11); else r.Left=Make(13); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 31, ["a1:4","a2:4","a3:4","a4:4","a5:4","d3","d5","d4","d1","d2"]),
        ("project-loop-selections", "Pair a=NewPair(1); Pair b=NewPair(7); int sum=0; for(int i=0;i<3;i++) { ref Pair r=ref Pick(ref a,ref b,(i&1)==0); Node old=r.Left; r.Left=Make(i+11); sum+=old.Value; } return sum+a.Left.Value+b.Left.Value;", 44, ["a1:4","a2:4","a3:4","a4:4","a5:4","d1","a6:4","d3","a7:4","d5","d6","d4","d7","d2"]),
        ("project-repeat-field", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; r.Left=Make(11); Node later=r.Left; r.Left=Make(13); return a.Left.Value+b.Left.Value+old.Value+later.Value;", 32, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d5","d3","d6","d4","d1","d2"]),
        ("project-disjoint-subtrees", "Siblings root=new() { Left=NewPair(1),Right=NewPair(7) }; ref Pair r=ref Pick(ref root.Left,ref root.Right,false); Node old=r.Left; r.Left=Make(11); return root.Left.Left.Value+root.Left.Right.Value+root.Right.Left.Value+root.Right.Right.Value+old.Value;", 31, ["a1:4","a2:4","a3:4","a4:4","a5:4","d3","d1","d2","d5","d4"]),
        ("project-array-field", "Arrays a=new() { Data=new[] { 1,3 } }; Arrays b=new() { Data=new[] { 7,9 } }; ref Arrays r=ref(false?ref a:ref b); int[] old=r.Data; r.Data=new[] { 11,13 }; return a.Data[0]+b.Data[0]+old[0];", 19, ["a1:8","a2:8","a3:8","d2","d3","d1"]),
        ("project-list-field", "Lists a=new() { Data=NewList(1) }; Lists b=new() { Data=NewList(7) }; ref Lists r=ref(false?ref a:ref b); List<int> old=r.Data; r.Data=NewList(11); return a.Data[0]+b.Data[0]+old[0];", 19, ["a1:4","a2:4","a3:4","d2","d3","d1"]),
        ("project-move-field-back", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; r.Left=old; return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value;", 20, ["a1:4","a2:4","a3:4","a4:4","d3","d4","d1","d2"]),
        ("project-restore-parameters", "Pair a=NewPair(1); Pair b=NewPair(7); Repair(ref a,ref b,false); return a.Left.Value+b.Left.Value;", 12, ["a1:4","a2:4","a3:4","a4:4","a5:4","d3","d5","d4","d1","d2"]),
        ("project-return-repaired-reference", "Pair a=NewPair(1); Pair b=NewPair(7); int value=Repair(ref a,ref b,false).Left.Value; return value+a.Left.Value+b.Left.Value;", 23, ["a1:4","a2:4","a3:4","a4:4","a5:4","d3","d5","d4","d1","d2"]),
        ("project-sibling-write", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; r.Right=Make(13); r.Left=Make(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 35, ["a1:4","a2:4","a3:4","a4:4","a5:4","d4","a6:4","d3","d6","d5","d1","d2"]),
        ("project-parent-write", "Pair a=NewPair(1); Pair b=NewPair(7); ref Pair r=ref Pick(ref a,ref b,false); Node old=r.Left; r=NewPair(11); return a.Left.Value+a.Right.Value+b.Left.Value+b.Right.Value+old.Value;", 35, ["a1:4","a2:4","a3:4","a4:4","a5:4","a6:4","d4","d3","d5","d6","d1","d2"]),
    ];

    public static IEnumerable<object[]> All()
    {
        foreach(var test in Cases) yield return [test.Name,Source(test.Body),test.Expected,test.Events.Count(e=>e[0]=='a')];
    }

    public static IEnumerable<object[]> Native()
    {
        foreach(var test in All()) foreach(var optimize in new[] { false,true }) yield return [.. test,optimize];
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach(var test in Cases) yield return (Source(test.Body),test.Events);
    }

    public static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        class Node { public int Value; }
        struct Pair { public Node Left; public Node Right; }
        class Box { public Node Left; public Node Right; }
        class Wrapper { public Box Child; }
        struct Nested { public Pair Data; public int Tag; }
        struct Siblings { public Pair Left; public Pair Right; }
        struct Arrays { public int[] Data; }
        struct Lists { public List<int> Data; }
        static class Program {
            static bool Flag() => true;
            static Node Make(int value) => new() { Value=value };
            static Pair NewPair(int value) => new() { Left=Make(value),Right=Make(value+2) };
            static Box NewBox(int value) => new() { Left=Make(value),Right=Make(value+2) };
            static List<int> NewList(int value) { List<int> list=new(1); list.Add(value); return list; }
            static ref Pair Pick(ref Pair a,ref Pair b,bool choose) => ref(choose?ref a:ref b);
            static ref Pair Repair(ref Pair a,ref Pair b,bool choose) {
                ref Pair r=ref Pick(ref a,ref b,choose); Node old=r.Left; r.Left=Make(11); return ref r;
            }
            public static int Main() { BODY }
        }
        """.Replace("BODY",body);
}
