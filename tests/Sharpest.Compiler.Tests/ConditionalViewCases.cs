namespace Sharpest.Compiler.Tests;

public static class ConditionalViewCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("view-choice-first", "int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan():b.AsSpan(); s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-second", "int[] a=Make(1); int[] b=Make(7); var s=false?a.AsSpan():b.AsSpan(); s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-lazy-bound", "int[] a=Make(1); int[] b=Make(7); var s=false?a.AsSpan(99):b.AsSpan(1); return s[0];", 8);
        yield return Case("view-choice-lazy-call", "int[] a=Make(1); int[] b=Make(7); int n=0; var s=false?Count(a,ref n):Count(b,ref n); return s[0]+n;", 8);
        yield return Case("view-choice-selector-once", "int[] a=Make(1); int[] b=Make(7); int n=0; var s=NextChoice(ref n)?a.AsSpan():b.AsSpan(); return s[0]+n;", 2);
        yield return Case("view-choice-same-owner", "int[] a=Make(1); var s=true?a.AsSpan(0,1):a.AsSpan(1,1); s[0]=11; return a[0]+a[1];", 13, 1);
        yield return Case("view-choice-readonly", "int[] a=Make(1); int[] b=Make(7); ReadOnlySpan<int> p=a; ReadOnlySpan<int> q=b; var s=false?p:q; return s[0]+s.Length;", 9);
        yield return Case("view-choice-mixed-permissions", "int[] a=Make(1); int[] b=Make(7); Span<int> p=a; ReadOnlySpan<int> q=b; var s=true?p:q; return s[0]+s.Length;", 3);
        yield return Case("view-choice-mixed-reversed", "int[] a=Make(1); int[] b=Make(7); ReadOnlySpan<int> p=a; Span<int> q=b; var s=false?p:q; return s[0]+s.Length;", 9);
        yield return Case("view-choice-target-arrays", "int[] a=Make(1); int[] b=Make(7); Span<int> s=false?a:b; s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-array-and-view", "int[] a=Make(1); int[] b=Make(7); var s=false?a:b.AsSpan(); s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-view-and-array", "int[] a=Make(1); int[] b=Make(7); var s=true?a.AsSpan():b; s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-readonly-target", "int[] a=Make(1); int[] b=Make(7); ReadOnlySpan<int> s=false?a:b; return s[0]+s.Length;", 9);
        yield return Case("view-choice-return", "int[] a=Make(1); int[] b=Make(7); var s=Select(a,b,false); s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-recursion", "int[] a=Make(1); int[] b=Make(7); var s=Recursive(a,b,3); s[0]++; return a[0]+b[0];", 9);
        yield return Case("view-choice-fields", "Pair p=new() { Left=Make(1),Right=Make(7) }; var s=Fields(ref p,false); s[0]++; return p.Left[0]+p.Right[0];", 9);
        yield return Case("view-choice-nested", "int[] a=Make(1); int[] b=Make(7); int[] c=Make(11); var s=true?(false?a.AsSpan():b.AsSpan()):c.AsSpan(); return s[0];", 7, 3);
        yield return Case("view-choice-last-use", "int[] a=Make(1); int[] b=Make(7); var s=false?a.AsSpan():b.AsSpan(); int n=s[0]; a=Make(11); b=Make(13); return n+a[0]+b[0];", 31, 4);
        yield return Case("view-choice-loop", "int[] a=Make(1); int[] b=Make(7); for(int i=0;i<3;i++) { var s=(i&1)==0?a.AsSpan():b.AsSpan(); s[0]++; } return a[0]+b[0];", 11);
        yield return Case("view-choice-foreach", "int[] a=Make(1); int[] b=Make(7); int total=0; foreach(var n in (false?a.AsSpan():b.AsSpan())) total+=n; return total;", 15);
        yield return Case("view-choice-element-ref", "int[] a=Make(1); int[] b=Make(7); ref int n=ref(false?a.AsSpan():b.AsSpan())[0]; n++; return a[0]+b[0];", 9);
        yield return Case("view-choice-copy-elements", "Point[] a=new Point[2]; Point[] b=new Point[2]; var s=false?a.AsSpan():b.AsSpan(); s[1].X=9; return a[1].X+b[1].X;", 9);
        yield return Case("view-choice-owned-elements", "Node[] a=new[] { new Node { Value=1 } }; Node[] b=new[] { new Node { Value=7 } }; var s=false?a.AsSpan():b.AsSpan(); s[0].Value++; return a[0].Value+b[0].Value;", 9, 4);
        yield return Case("view-choice-extra-temporary", "int[] a=Make(1); int[] b=Make(7); var s=false?Extra(a,Make(11)):Extra(b,Make(13)); return s[0];", 7, 3);
        yield return Case("view-choice-empty", "int[] a=new int[0]; int[] b=new int[0]; var s=false?a.AsSpan():b.AsSpan(); return s.Length;", 0, 0);
        yield return Case("view-choice-nested-slice", "int[] a=Make(1); int[] b=Make(7); var s=(false?a.AsSpan():b.AsSpan()).Slice(1,1); s[0]=11; return a[0]+b[1];", 12);
        yield return Case("view-choice-sibling-field", "Pair p=new() { Left=Make(1),Right=Make(7) }; var s=true?p.Left.AsSpan():p.Left.AsSpan(1); p.Right[0]=11; return s[0]+p.Right[0];", 12);
        yield return Case("view-choice-parent-resume", "int[] a=Make(1); int[] b=Make(7); Span<int> p=a; Span<int> q=b; var s=false?p:q; s[0]++; p[0]++; q[0]++; return a[0]+b[0];", 11);
        yield return Case("view-choice-call-branch", "int[] a=Make(1); int[] b=Make(7); int[] c=Make(11); var s=true?Select(a,b,false):c.AsSpan(); s[0]++; return a[0]+b[0]+c[0];", 20, 3);
        yield return Case("view-choice-byte", "byte[] a=new byte[] { 1,2 }; byte[] b=new byte[] { 7,8 }; var s=false?a.AsSpan():b.AsSpan(); s[0]++; return a[0]+b[0];", 9);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var test in All()) foreach (var optimize in new[] { false,true }) yield return [.. test,optimize];
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach (var test in All())
        {
            string[] events = (string)test[0] switch
            {
                "view-choice-same-owner" => ["a1:8","d1"],
                "view-choice-nested" or "view-choice-call-branch" => ["a1:8","a2:8","a3:8","d3","d2","d1"],
                "view-choice-last-use" => ["a1:8","a2:8","a3:8","d1","a4:8","d2","d4","d3"],
                "view-choice-copy-elements" => ["a1:16","a2:16","d2","d1"],
                "view-choice-fields" or "view-choice-sibling-field" => ["a1:8","a2:8","d1","d2"],
                "view-choice-owned-elements" => ["a1:8","a2:4","a3:8","a4:4","d4","d3","d2","d1"],
                "view-choice-extra-temporary" => ["a1:8","a2:8","a3:8","d3","d2","d1"],
                "view-choice-empty" => [],
                "view-choice-byte" => ["a1:2","a2:2","d2","d1"],
                _ => ["a1:8","a2:8","d2","d1"]
            };
            yield return ((string)test[1],events);
        }
    }

    private static object[] Case(string name,string body,int expected,int allocations=2) => [name,Source(body),expected,allocations];

    public static string Source(string body) => SpanCases.Source(body).Replace("public static int Main()", """
        static Span<int> Select(Span<int> a,Span<int> b,bool choose) => choose?a:b;
        static Span<int> Recursive(Span<int> a,Span<int> b,int count) => count<=0?a:Recursive(b,a,count-1);
        static Span<int> Fields(ref Pair p,bool choose) => choose?p.Left:p.Right;
        static Span<int> Count(Span<int> value,ref int calls) { calls++; return value; }
        static Span<int> Extra(Span<int> value,int[] extra) => value;
        static bool NextChoice(ref int n) { n++; return (n&1)==1; }
        public static int Main()
        """).Replace("new[] { n,n+1,n+2 }", "new[] { n,n+1 }")
        .Replace("public struct Point", "public class Node { public int Value; }\npublic struct Point");
}
