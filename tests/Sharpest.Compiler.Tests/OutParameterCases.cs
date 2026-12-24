namespace Sharpest.Compiler.Tests;

public static class OutParameterCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("out-scalar", "int x; Set(out x,7); return x;", 7, 0);
        yield return Case("out-scalar-snapshot", "int x=7; Set(out x,x+2); return x;", 9, 0);
        yield return Case("out-invalidates-range", "int x=7; Set(out x,-7); return x%3+10;", 9, 0);
        yield return Case("out-bool", "bool x; SetBool(out x,true); return x ? 7 : 0;", 7, 0);
        yield return Case("out-success", "int x; bool ok=TryDouble(7,out x); return ok ? x : 99;", 14, 0);
        yield return Case("out-failure", "int x=9; bool ok=TryDouble(-1,out x); return ok ? 99 : x;", 0, 0);
        yield return Case("out-short-circuit", "int x; bool ok=TryDouble(7,out x) && x>10; return ok ? x : 99;", 14, 0);
        yield return Case("out-short-circuit-failure", "int x; bool ok=TryDouble(-1,out x) && x>10; return ok ? 99 : x;", 0, 0);
        yield return Case("out-skipped-call", "int x=7; bool ok=false && TryDouble(3,out x); return x;", 7, 0);
        yield return Case("out-return-expression", "int x; bool ok=Forward(out x,7); return ok ? x : 99;", 7, 0);
        yield return Case("out-fieldwise-copy", "Point p; MakePoint(out p,3); return p.X*10+p.Y;", 34, 0);
        yield return Case("out-copy-field", "Point p; Set(out p.X,3); p.Y=4; return p.X*10+p.Y;", 34, 0);
        yield return Case("out-disjoint-fields", "Point p; SetTwo(out p.X,out p.Y,3); return p.X*10+p.Y;", 34, 0);
        yield return Case("out-reference-local", "int x=2; ref int y=ref x; Set(out y,7); return y+x;", 14, 0);
        yield return Case("out-owned-new", "Leaf x; Make(out x,7); return x.Value;", 7, 1);
        yield return Case("out-owned-replace-snapshot", "Leaf x=New(2); Make(out x,x.Value+5); return x.Value;", 7, 2);
        yield return Case("out-owned-replace-in-snapshot", "Leaf x=New(2); Make(out x,Read(x)+5); return x.Value;", 7, 2);
        yield return Case("out-owned-twice", "Leaf x; MakeTwice(out x,7); return x.Value;", 7, 2);
        yield return Case("out-owned-reinitialize-moved", "Leaf x=New(2); Leaf old=x; Make(out x,7); return x.Value+old.Value;", 9, 2);
        yield return Case("out-owned-transfer", "Leaf x; Make(out x,7); Leaf y=x; return y.Value;", 7, 1);
        yield return Case("out-owned-forward", "Leaf x; ForwardLeaf(out x,7); return x.Value;", 7, 1);
        yield return Case("out-owned-loop", "Leaf x=New(1); for(int i=0;i<4;i++) Make(out x,x.Value+1); return x.Value;", 5, 5);
        yield return Case("out-owned-struct", "Owner o; MakeOwner(out o,3); return o.Left.Value+o.Right.Value+o.Tag;", 30, 2);
        yield return Case("out-partial-owned-struct", "Owner o; o.Left=New(1); MakeOwner(out o,3); return o.Left.Value+o.Tag;", 26, 3);
        yield return Case("out-moved-owned-field", "Owner o; MakeOwner(out o,2); Leaf old=o.Left; Make(out o.Left,7); return old.Value+o.Left.Value;", 9, 3);
        yield return Case("out-owned-field", "Holder h=new() { Child=New(2),Tag=3 }; Make(out h.Child,h.Child.Value+h.Tag); return h.Child.Value;", 5, 3);
        yield return Case("out-owned-field-alias", "Holder h=new() { Child=New(2),Tag=3 }; ref Leaf x=ref h.Child; Make(out x,7); return x.Value;", 7, 3);
        yield return Case("out-temporary-owner", "int count=0; Make(out NewHolder(++count).Child,++count); return count;", 2, 3);
        yield return Case("out-owned-array", "Leaf[] a; MakeArray(out a,3); return a.Length+a[0].Value+a[1].Value;", 9, 3);
        yield return Case("out-owned-array-replace", "Leaf[] a; MakeArray(out a,3); MakeArray(out a,a[1].Value+1); return a[0].Value;", 5, 6);
        yield return Case("out-element-once", "int i=0; Leaf[] a; MakeArray(out a,3); Make(out a[i++],7); return i+a[0].Value+a[1].Value;", 12, 4);
        yield return Case("out-copy-element", "int[] a={ 2,3 }; int i=0; Set(out a[i++],a[1]+4); return i+a[0];", 8, 1);
        yield return Case("out-view-element", "int[] a={ 2,3 }; Span<int> s=a; Set(out s[0],7); return s[0];", 7, 1);
        yield return Case("out-list-success", "List<Leaf> a; bool ok=TryBuild(3,-1,out a); return ok ? a.Count+a[2].Value : 99;", 5, 4);
        yield return Case("out-list-failure-prefix", "List<Leaf> a; bool ok=TryBuild(5,2,out a); return ok ? 99 : a.Count;", 0, 3);
        yield return Case("out-list-failure-empty", "List<Leaf> a; bool ok=TryBuild(5,0,out a); return ok ? 99 : a.Count;", 0, 0);
        yield return Case("out-list-replace", "List<Leaf> a; TryBuild(2,-1,out a); TryBuild(1,-1,out a); return a.Count;", 1, 5);
        yield return Case("out-list-view-element", "List<Leaf> a; TryBuild(2,-1,out a); Span<Leaf> view=CollectionsMarshal.AsSpan(a); Make(out view[1],7); return view[1].Value;", 7, 4);
        yield return Case("out-branch", "Leaf a; if(true) Make(out a,3); else Make(out a,4); return a.Value;", 3, 1);
        yield return Case("out-returned-reference", "Holder h=NewHolder(7); int n; ref int r=ref Report(ref h,out n); r+=1; return r+n;", 15, 2);
        yield return Case("out-recursion", "int n; Recur(out n,5); return n;", 6, 0);
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    private static object[] Case(string name, string body, int expected, int allocations) =>
        [name, Source(body), expected, allocations];

    public static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        class Leaf { public int Value; }
        class Holder { public Leaf Child; public int Tag; }
        struct Point { public int X; public int Y; }
        struct Owner { public Leaf Left; public Leaf Right; public int Tag; }
        static class Program {
          static Leaf New(int value) => new() { Value=value };
          static Holder NewHolder(int value) => new() { Child=New(value),Tag=value };
          static int Read(in Leaf value) => value.Value;
          static void Set(out int value,int n) { value=n; }
          static void SetBool(out bool value,bool n) { value=n; }
          static void SetTwo(out int a,out int b,int n) { a=n; b=n+1; }
          static bool Forward(out int value,int n) { Set(out value,n); return value>0; }
          static bool TryDouble(int n,out int value) {
            if(n<0) { value=0; return false; } value=n*2; return true;
          }
          static void MakePoint(out Point value,int n) { value.X=n; value.Y=n+1; }
          static void Make(out Leaf value,int n) { value=New(n); }
          static void MakeTwice(out Leaf value,int n) { value=New(1); value=New(n); }
          static void ForwardLeaf(out Leaf value,int n) { Make(out value,n); }
          static void MakeOwner(out Owner value,int n) { value.Left=New(n); value.Right=New(n+1); value.Tag=n+20; }
          static void MakeArray(out Leaf[] value,int n) { value=new[] { New(n),New(n+1) }; }
          static bool TryBuild(int count,int failAt,out List<Leaf> value) {
            value=new();
            for(int i=0;i<count;i++) {
              if(i==failAt) { value=new(); return false; }
              value.Add(New(i));
            }
            return true;
          }
          static ref int Report(ref Holder value,out int tag) { tag=value.Tag; return ref value.Tag; }
          static void Recur(out int value,int depth) {
            if(depth==0) { value=1; return; } Recur(out value,depth-1); value++;
          }
        """ + extra + " public static int Main() { " + body + " } }";
}
