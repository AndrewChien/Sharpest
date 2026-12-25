namespace Sharpest.Compiler.Tests;

public static class ConditionalRefCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("conditional-first", "int a=1; int b=7; ref int r=ref(true?ref a:ref b); r=9; return a+b;", 16);
        yield return Case("conditional-second", "int a=1; int b=7; ref int r=ref(false?ref a:ref b); r=9; return a+b;", 10);
        yield return Case("conditional-value", "int a=1; int b=7; return false?ref a:ref b;", 7);
        yield return Case("conditional-store", "int a=1; int b=7; (false?ref a:ref b)=9; return a+b;", 10);
        yield return Case("conditional-compound-once", "int a=1; int b=7; int n=0; (Next(ref n)?ref a:ref b)+=3; return a+b+n;", 12);
        yield return Case("conditional-increment", "int a=1; int b=7; int old=(false?ref a:ref b)++; return old+a+b;", 16);
        yield return Case("conditional-unselected-bound", "int[] a=new[] { 1 }; int[] b=new[] { 7 }; ref int r=ref(false?ref a[99]:ref b[0]); r++; return a[0]+b[0];", 9, 2);
        yield return Case("conditional-nested-bounds", "int[] a=new[] { 1 }; int[] b=new[] { 7 }; ref int r=ref(true?ref(false?ref a[99]:ref a[0]):ref b[99]); r++; return a[0]+b[0];", 9, 2);
        yield return Case("conditional-unselected-call", "int a=1; int b=7; int n=0; ref int r=ref(false?ref Count(ref a,ref n):ref Count(ref b,ref n)); r++; return a+b+n;", 10);
        yield return Case("conditional-nested", "Pair p=new() { X=1,Y=7,Tag=3 }; int a=11; ref int r=ref(true?ref(false?ref p.X:ref p.Y):ref a); p.Tag=4; r++; return p.X+p.Y+p.Tag+a;", 24);
        yield return Case("conditional-call-branch", "int a=1; int b=7; int c=11; ref int r=ref(true?ref Select(ref a,ref b,false):ref c); r++; return a+b+c;", 20);
        yield return Case("conditional-parents", "int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref(false?ref p:ref q); r++; p++; q++; return a+b;", 11);
        yield return Case("conditional-same-source", "int a=7; ref int r=ref(true?ref a:ref a); r++; return a;", 8);
        yield return Case("conditional-readonly", "int a=1; int b=7; ref readonly int r=ref(false?ref Frozen(in a,in b,true):ref b); return r+a+b;", 15);
        yield return Case("conditional-node-move", "Node a=Make(1); Node b=Make(7); Node c=(false?ref a:ref b); return c.Value;", 7, 2);
        yield return Case("conditional-node-replace", "Node a=Make(1); Node b=Make(7); (false?ref a:ref b)=Make(11); return a.Value+b.Value;", 12, 3);
        yield return Case("conditional-node-field", "Node a=Make(1); Node b=Make(7); (false?ref a:ref b).Value++; return a.Value+b.Value;", 9, 2);
        yield return Case("conditional-root-and-field", "Node a=Make(1); Holder h=new() { Child=Make(7),Tag=3 }; (false?ref a:ref h.Child)=Make(11); return a.Value+h.Child.Value;", 12, 4);
        yield return Case("conditional-payload-fields", "Node a=Make(1); Node b=Make(7); (false?ref a.Value:ref b.Value)++; return a.Value+b.Value;", 9, 2);
        yield return Case("conditional-owned-readonly", "Node a=Make(7); ref readonly Node r=ref(true?ref FrozenNodes(in a,in a,true):ref a); return r.Value+a.Value;", 14, 1);
        yield return Case("conditional-readonly-root-return", "Node a=Make(1); Node b=Make(7); return ChoiceFrozen(in a,in b,false).Value+a.Value;", 8, 2);
        yield return Case("conditional-readonly-field-return", "Node a=Make(1); Node b=Make(7); return ChoiceField(in a,in b,false)+a.Value;", 8, 2);
        yield return Case("conditional-element-first", "Node[] a=new[] { Make(1) }; Node b=Make(7); (true?ref a[0]:ref b)=Make(11); return a[0].Value+b.Value;", 18, 4);
        yield return Case("conditional-element-second", "Node[] a=new[] { Make(1) }; Node b=Make(7); (false?ref b:ref a[0])=Make(11); return a[0].Value+b.Value;", 18, 4);
        yield return Case("conditional-span-elements", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; Span<int> s=a; Span<int> t=b; ref int r=ref(false?ref s[0]:ref t[1]); r++; return a[0]+b[1];", 10, 2);
        yield return Case("conditional-array-handle", "int[] a=new[] { 1,2 }; int[] b=new[] { 7,8 }; ref int[] r=ref(false?ref a:ref b); r[0]++; return a[0]+b[1];", 9, 2);
        yield return Case("conditional-list-handle", "List<int> a=new(); a.Add(1); List<int> b=new(); b.Add(7); ref List<int> r=ref(false?ref a:ref b); r.Add(11); return a.Count+b.Count;", 3, 2);
        yield return Case("conditional-return", "int a=1; int b=7; Choose(ref a,ref b,false)++; return a+b;", 9);
        yield return Case("conditional-recursive-return", "int a=1; int b=7; RecursiveChoice(ref a,ref b,3)++; return a+b;", 9);
        yield return Case("conditional-field-return", "Pair p=new() { X=1,Y=7,Tag=3 }; ref int r=ref FieldChoice(ref p,false); p.Tag=4; r=9; return p.X+p.Y+p.Tag;", 14);
        yield return Case("conditional-signed-store", "int a=7; int b=7; (false?ref a:ref b)=-7; return b%3+128;", 127);
        yield return Case("conditional-signed-load", "int a=7; int b=-7; return (false?ref a:ref b)%3+128;", 127);
        yield return Case("conditional-signed-call", "int a=7; int b=7; Set(ref(false?ref a:ref b)); return b%3+128;", 127);
        yield return Case("conditional-two-phase-parent", "int a=1; int b=7; ref int r=ref(false?ref a:ref b); Add(ref r,r); return a+b;", 15);
        yield return Case("conditional-out", "int a=1; int b=7; Output(out(false?ref a:ref b)); return a+b;", 12);
        yield return Case("conditional-loop", "int a=1; int b=7; for(int i=0;i<3;i++) { ref int r=ref(i==0?ref a:ref b); r++; } a++; b++; return a+b;", 13);
        yield return Case("conditional-branch-temporary", "Node a=Make(1); Node b=Make(7); ref Node r=ref(true?ref WithExtra(ref a,Make(3)):ref WithExtra(ref b,Make(5))); r.Value++; return a.Value+b.Value;", 9, 3);
        yield return Case("conditional-second-temporary", "Node a=Make(1); Node b=Make(7); ref Node r=ref(false?ref WithExtra(ref a,Make(3)):ref WithExtra(ref b,Make(5))); r.Value++; return a.Value+b.Value;", 9, 3);
        yield return Case("conditional-byte", "byte a=1; byte b=7; ref byte r=ref(false?ref a:ref b); r++; return r+128;", 136);
        yield return Case("conditional-owned-struct", "OwnedPair a=new() { Left=Make(1),Right=Make(2) }; OwnedPair b=new() { Left=Make(7),Right=Make(8) }; OwnedPair c=(true?ref a:ref b); return c.Left.Value+c.Right.Value;", 3, 4);
    }

    public static IEnumerable<(string Source, string[] Events)> ResourceTraces()
    {
        var allocated = new Dictionary<string, string[]> {
            ["conditional-unselected-bound"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-nested-bounds"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-node-move"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-node-replace"] = ["a1:4","a2:4","a3:4","d2","d3","d1"],
            ["conditional-node-field"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-root-and-field"] = ["a1:4","a2:16","a3:4","a4:4","d3","d4","d2","d1"],
            ["conditional-payload-fields"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-owned-readonly"] = ["a1:4","d1"],
            ["conditional-readonly-root-return"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-readonly-field-return"] = ["a1:4","a2:4","d2","d1"],
            ["conditional-element-first"] = ["a1:8","a2:4","a3:4","a4:4","d2","d3","d4","d1"],
            ["conditional-element-second"] = ["a1:8","a2:4","a3:4","a4:4","d2","d3","d4","d1"],
            ["conditional-span-elements"] = ["a1:8","a2:8","d2","d1"],
            ["conditional-array-handle"] = ["a1:8","a2:8","d2","d1"],
            ["conditional-list-handle"] = ["a1:16","a2:16","d2","d1"],
            ["conditional-branch-temporary"] = ["a1:4","a2:4","a3:4","d3","d2","d1"],
            ["conditional-second-temporary"] = ["a1:4","a2:4","a3:4","d3","d2","d1"],
            ["conditional-owned-struct"] = ["a1:4","a2:4","a3:4","a4:4","d1","d2","d3","d4"]
        };
        foreach (var test in All())
            yield return ((string)test[1], (int)test[3] == 0 ? [] : allocated[(string)test[0]]);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var test in All()) foreach (var optimize in new[] { false, true }) yield return [.. test, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations = 0) => [name, Source(body), expected, allocations];

    public static string Source(string body) => MultiSourceBorrowCases.Source(body)
        .Replace("static class Program", "struct OwnedPair { public Node Left; public Node Right; }\nstatic class Program")
        .Replace("public static int Main()", """
            static ref int Count(ref int value,ref int calls) { calls++; return ref value; }
            static ref int Choose(ref int a,ref int b,bool choose) => ref(choose?ref a:ref b);
            static ref int FieldChoice(ref Pair p,bool choose) => ref(choose?ref p.X:ref p.Y);
            static ref int RecursiveChoice(ref int a,ref int b,int n) => ref(n<=0?ref a:ref RecursiveChoice(ref b,ref a,n-1));
            static ref Node WithExtra(ref Node value,Node extra) => ref value;
            static ref readonly Node ChoiceFrozen(in Node a,in Node b,bool choose) => ref(choose?ref a:ref b);
            static ref readonly int ChoiceField(in Node a,in Node b,bool choose) => ref(choose?ref a.Value:ref b.Value);
            public static int Main()
            """);
}
