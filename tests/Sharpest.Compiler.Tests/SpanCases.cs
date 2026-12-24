namespace Sharpest.Compiler.Tests;

public static class SpanCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("span-implicit", "int[] a=Make(7); Span<int> s=a; s[1]=9; return a[1];", 9, 1);
        yield return Case("span-readonly", "int[] a=Make(7); ReadOnlySpan<int> s=a; return s[1]+s.Length;", 11, 1);
        yield return Case("span-construct", "int[] a=Make(7); Span<int> s=new Span<int>(a,1,2); return s[0]+s.Length;", 10, 1);
        yield return Case("span-readonly-construct", "int[] a=Make(7); ReadOnlySpan<int> s=new ReadOnlySpan<int>(a,1,1); return s[0];", 8, 1);
        yield return Case("span-as-span", "int[] a=Make(7); var s=a.AsSpan(); return s.Length+s[0];", 10, 1);
        yield return Case("span-as-span-start", "int[] a=Make(7); var s=a.AsSpan(1); return s.Length+s[0];", 10, 1);
        yield return Case("span-as-span-range", "int[] a=Make(7); var s=a.AsSpan(1,1); return s.Length+s[0];", 9, 1);
        yield return Case("span-slice", "int[] a=Make(7); Span<int> s=a; var t=s.Slice(1); return t.Length+t[0];", 10, 1);
        yield return Case("span-nested-slice", "int[] a=Make(7); Span<int> s=a; var t=s.Slice(1,2).Slice(1,1); t[0]=11; return a[2];", 11, 1);
        yield return Case("span-empty-end", "int[] a=Make(7); Span<int> s=a; var t=s.Slice(s.Length,0); return t.Length;", 0, 1);
        yield return Case("span-empty-array", "int[] a=new int[0]; Span<int> s=a; return s.Slice(0).Length;", 0, 0);
        yield return Case("span-bool", "bool[] a=new bool[3]; Span<bool> s=a; s[1]=true; return a[1] ? 7 : 0;", 7, 1);
        yield return Case("span-struct", "Point[] a=new Point[2]; Span<Point> s=a; s[1].X=7; s[1].Y=8; return a[1].X+a[1].Y;", 15, 1);
        yield return Case("span-copy-snapshot", "Point[] a=new Point[2]; Span<Point> s=a; s[1]=new() { X=7,Y=8 }; Point p=s[1]; s[1].X=9; return p.X+s[1].X;", 16, 1);
        yield return Case("span-function", "int[] a=Make(1); Span<int> s=a; Fill(s); return Sum(s)+s[0];", 31, 1);
        yield return Case("span-array-argument", "int[] a=Make(1); Fill(a); return Sum(a);", 24, 1);
        yield return Case("span-temporary-argument", "return Sum(new int[] { 1,2,7 });", 10, 1);
        yield return Case("span-mutable-reborrow", "int[] a=Make(1); Span<int> s=a; Span<int> t=s; t[0]=7; int x=t[0]; s[1]=8; return x+s[1];", 15, 1);
        yield return Case("span-readonly-copies", "int[] a=Make(7); ReadOnlySpan<int> s=a; ReadOnlySpan<int> t=s; return s[0]+t[1];", 15, 1);
        yield return Case("span-readonly-reborrow", "int[] a=Make(7); Span<int> s=a; ReadOnlySpan<int> t=s; int x=t[1]; s[0]=1; return x+s[0];", 9, 1);
        yield return Case("span-index-once", "int[] a=Make(1); Span<int> s=a; int i=0; s[Next(ref i)]+=7; return s[0]*10+i;", 81, 1);
        yield return Case("span-index-ref", "int[] a=Make(1); Span<int> s=a; int i=0; ref int r=ref s[i]; i=1; r=7; return a[0]*10+i;", 71, 1);
        yield return Case("span-element-return", "int[] a=Make(1); Span<int> s=a; ref int r=ref Scalar(ref s[1]); r=7; return a[1];", 7, 1);
        yield return Case("span-return-field", "Owner o=new() { Values=Make(7) }; var s=BorrowField(ref o); s[1]=11; return o.Values[1];", 11, 1);
        yield return Case("span-return-array", "int[] a=Make(7); var s=Borrow(ref a); s[1]=11; return a[1];", 11, 1);
        yield return Case("span-return-view", "int[] a=Make(7); Span<int> s=a; var t=Tail(s); t[0]=11; return a[1];", 11, 1);
        yield return Case("span-return-readonly", "int[] a=Make(7); Span<int> s=a; var t=ReadTail(s); return t[0]+t.Length;", 10, 1);
        yield return Case("span-return-branch", "int[] a=Make(7); Span<int> s=a; var t=Choose(s,1); return t[0]+t.Length;", 10, 1);
        yield return Case("span-return-recursion", "int[] a=Make(7); Span<int> s=a; var t=Recurse(s,2); return t[0]+t.Length;", 10, 1);
        yield return Case("span-after-last-use", "int[] a=Make(7); Span<int> s=a; int x=s[1]; a=Make(1); return x+a[0];", 9, 2);
        yield return Case("span-owned-field", "Owner o=new() { Values=Make(7),Tag=3 }; Span<int> s=o.Values; s[1]=8; return o.Tag+s[1];", 11, 1);
        yield return Case("span-brother-field", "Pair p=new() { Left=Make(1),Right=Make(7) }; Span<int> l=p.Left; Span<int> r=p.Right; l[0]=r[0]; return l[0]+r[1];", 15, 2);
        yield return Case("span-loop", "int sum=0; for(int i=0;i<3;i++) { int[] a=Make(i); Span<int> s=a; sum+=Sum(s.Slice(1)); } return sum;", 15, 3);
        yield return Case("span-bounds-once", "int[] a=Make(7); int i=0; Span<int> s=a.AsSpan(Next(ref i),Next(ref i)); return s[0]+i;", 9, 1);
        yield return Case("span-nested-ref-field", "Point[] a=new Point[2]; Span<Point> s=a; ref Point p=ref s[1]; p.X=7; return a[1].X;", 7, 1);
        yield return Case("span-loop-mutation", "int[] a=Make(1); Span<int> s=a; for(int i=0;i<s.Length;i++) s[i]+=7; return s[0]+s[2];", 18, 1);
        yield return Case("span-branch-reborrow", "int[] a=Make(1); Span<int> s=a; if(s[0]==1) { var t=s.Slice(1); t[0]=7; } s[0]=8; return s[0]+s[1];", 15, 1);
        yield return Case("span-readonly-slices", "int[] a=Make(7); ReadOnlySpan<int> s=a; var t=s.Slice(0,1); var u=s.Slice(1,1); return t[0]+u[0];", 15, 1);
        yield return Case("span-explicit-system", "int[] a=Make(7); System.Span<int> s=new System.Span<int>(a); return s[0];", 7, 1);
        yield return Case("span-implicit-new", "int[] a=Make(7); Span<int> s=new(a,1,1); return s[0];", 8, 1);
        yield return Case("span-readonly-ref-element", "int[] a=Make(7); ReadOnlySpan<int> s=a; ref readonly int r=ref s[1]; return r;", 8, 1);
        yield return Case("span-temporary-element", "int[] a=Make(7); Span<int> s=a; s.Slice(1,1)[0]+=3; return a[1];", 11, 1);
        yield return Case("span-return-readonly-array", "int[] a=Make(7); var s=ReadArray(in a); return s[1];", 8, 1);
        yield return Case("span-extra-input", "int[] a=Make(1); int[] b=Make(7); var s=Second(a,b); a[0]=4; s[1]=11; return a[0]+b[1];", 15, 2);
        yield return Case("span-extra-input-temporary", "int[] b=Make(7); var s=Second(new int[] { 1,2,3 },b); s[1]=11; return b[1];", 11, 2);
        yield return Case("span-extra-shared-input", "int[] b=Make(7); var s=ReadSecond(b,b); return s[1]+b[0];", 15, 1);
        yield return Case("span-extra-array-input", "int[] a=Make(1); int[] b=Make(7); var s=ArraySecond(in a,ref b); a=Make(4); s[1]=11; return a[0]+b[1];", 15, 3);
        yield return Case("span-extra-input-recursion", "int[] a=Make(1); int[] b=Make(7); var s=Multi(a,b,2); a[0]=4; return a[0]+s[0];", 13, 2);
        yield return Case("span-extra-input-branch", "int[] a=Make(1); int[] b=Make(7); var s=BranchSecond(a,b,true); a[0]=4; return a[0]+s[1];", 12, 2);

    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }
    public static string Source(string body) => """
        using System;
        public struct Point { public int X; public int Y; }
        public struct Owner { public int[] Values; public int Tag; }
        public struct Pair { public int[] Left; public int[] Right; }
        public static class Program
        {
            static int[] Make(int n) => new[] { n,n+1,n+2 };
            static int Sum(ReadOnlySpan<int> s) { int sum=0; for(int i=0;i<s.Length;i++) sum+=s[i]; return sum; }
            static void Fill(Span<int> s) { for(int i=0;i<s.Length;i++) s[i]=i+7; }
            static Span<int> BorrowField(ref Owner o) => o.Values;
            static Span<int> Borrow(ref int[] a) => a;
            static Span<int> Tail(Span<int> s) => s.Slice(1);
            static ReadOnlySpan<int> ReadArray(in int[] a) => a;
            static ReadOnlySpan<int> ReadTail(ReadOnlySpan<int> s) => s.Slice(1);
            static Span<int> Choose(Span<int> s,int n) { if(n==0) return s; return s.Slice(1); }
            static Span<int> Recurse(Span<int> s,int n) { if(n==0) return s.Slice(1); return Recurse(s,n-1); }
            static ref int Scalar(ref int n) => ref n;
            static Span<int> Second(Span<int> a,Span<int> b) { a[0]++; return b; }
            static ReadOnlySpan<int> ReadSecond(ReadOnlySpan<int> a,ReadOnlySpan<int> b) => b;
            static Span<int> ArraySecond(in int[] a,ref int[] b) => b;
            static Span<int> Multi(Span<int> a,Span<int> b,int n) { if(n<=0) return b; return Multi(a,b.Slice(1),n-1); }
            static Span<int> BranchSecond(Span<int> a,Span<int> b,bool choose) { if(choose) return b; return b.Slice(1); }
            static int Replace(ref int[] a) { a=Make(7); return 0; }
            static int Next(ref int n) { int old=n; n++; return old; }
            public static int Main()
        """ + " { " + body + " } }";
}
