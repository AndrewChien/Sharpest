namespace Sharpest.Compiler.Tests;

public static class ArrayCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("array-zeroed", "int[] a=new int[3]; return a[0]+a[2]+a.Length;", 3, 1);
        yield return Case("array-bool", "bool[] a=new bool[3]; a[1]=true; return a[0] ? 0 : a[1] ? a.Length : 0;", 3, 1);
        yield return Case("array-struct-zero", "Point[] a=new Point[2]; return a[1].X+a[0].Y+a.Length;", 2, 1);
        yield return Case("array-struct-field", "Point[] a=new Point[2]; a[1].X=7; a[1].Y=8; return a[1].X+a[1].Y;", 15, 1);
        yield return Case("array-struct-snapshot", "Point[] a=new Point[2]; a[1]=new() { X=7,Y=8 }; Point p=a[1]; a[1].X=9; return p.X+a[1].X;", 16, 1);
        yield return Case("array-dynamic", "int n=3; int[] a=new int[n]; for(int i=0;i<a.Length;i++) a[i]=i+1; return Sum(in a);", 6, 1);
        yield return Case("array-empty", "int[] a=new int[0]; return a.Length;", 0, 0);
        yield return Case("array-empty-move", "int[] a=new int[0]; int[] b=a; return b.Length;", 0, 0);
        yield return Case("array-initializer", "int[] a=new int[] { 1,2,7 }; return Sum(in a);", 10, 1);
        yield return Case("array-inferred", "var a=new[] { 1,2,7 }; return a[2];", 7, 1);
        yield return Case("array-contextual", "int[] a={ 1,2,7 }; return a[2];", 7, 1);
        yield return Case("array-sized-init", "int[] a=new int[3] { 1,2,7 }; return a[2];", 7, 1);
        yield return Case("array-bool-init", "var a=new[] { false,true }; return a[1] ? 7 : 0;", 7, 1);
        yield return Case("array-struct-init", "Point[] a=new Point[] { new() { X=7,Y=8 } }; return a[0].X+a[0].Y;", 15, 1);
        yield return Case("array-move", "int[] a=Make(7); int[] b=a; return Sum(in b);", 24, 1);
        yield return Case("array-pass-return", "int[] a=Make(7); int[] b=Pass(a); return b[0];", 7, 1);
        yield return Case("array-consume", "int[] a=Make(7); return Consume(a);", 7, 1);
        yield return Case("array-overwrite", "int[] a=Make(1); a=Make(7); return a[0];", 7, 2);
        yield return Case("array-self", "int[] a=Make(7); a=a; return a[0];", 7, 1);
        yield return Case("array-in", "int[] a=Make(7); return Sum(in a)+a[0];", 31, 1);
        yield return Case("array-ref", "int[] a=Make(1); Replace(ref a,7); return a[0];", 7, 2);
        yield return Case("array-in-temporary", "return Sum(Make(7));", 24, 1);
        yield return Case("array-ref-root", "int[] a=Make(1); ref int[] r=ref a; r=Make(7); return a[0];", 7, 2);
        yield return Case("array-return-root", "int[] a=Make(1); ref int[] r=ref Identity(ref a); r=Make(7); return a[0];", 7, 2);
        yield return Case("array-return-frozen", "int[] a=Make(7); ref readonly int[] r=ref Freeze(in a); return r[0]+r.Length;", 10, 1);
        yield return Case("array-ref-element", "int[] a=Make(1); ref int r=ref a[1]; r=7; return a[1];", 7, 1);
        yield return Case("array-ref-struct-field", "Point[] a=new Point[2]; ref int r=ref a[1].X; r=7; return a[1].X;", 7, 1);
        yield return Case("array-ref-struct", "Point[] a=new Point[2]; ref Point r=ref a[1]; r=new() { X=7,Y=8 }; return a[1].X+a[1].Y;", 15, 1);
        yield return Case("array-shared-elements", "int[] a=Make(7); ref readonly int r=ref a[0]; ref readonly int s=ref a[1]; return r+s;", 15, 1);
        yield return Case("array-element-call", "int[] a=Make(1); Set(ref a[1],7); return a[1];", 7, 1);
        yield return Case("array-element-return-call", "int[] a=Make(1); ref int r=ref Scalar(ref a[1]); r=7; return a[1];", 7, 1);
        yield return Case("array-element-through-root", "int[] a=Make(1); ref int[] r=ref a; ref int s=ref r[1]; s=7; return a[1];", 7, 1);
        yield return Case("array-index-once", "int[] a=Make(1); int i=0; a[Next(ref i)]+=7; return a[0]*10+i;", 81, 1);
        yield return Case("array-postfix-once", "int[] a=Make(1); int i=0; int x=a[Next(ref i)]++; return x*100+a[0]*10+i;", 121, 1);
        yield return Case("array-index-snapshot", "int[] a=new int[2]; int i=0; a[i]=(i=1)+7; return a[0]*10+a[1]+i;", 81, 1);
        yield return Case("array-owning-temp-index", "return Make(7)[1];", 8, 1);
        yield return Case("array-owning-temp-length", "return Make(7).Length;", 3, 1);
        yield return Case("array-loop-exits", "int sum=0; for(int i=0;i<5;i++) { int[] a=Make(i); if(i==1) continue; sum+=a[0]; if(i==3) break; } return sum;", 5, 4);
        yield return Case("array-struct-owner", "Owner o=new() { Values=Make(7),Tag=8 }; return o.Values[0]+o.Tag;", 15, 1);
        yield return Case("array-class-owner", "Holder h=new() { Value=new() { Values=Make(7),Tag=8 } }; return h.Value.Values[0]+h.Value.Tag;", 15, 2);
        yield return Case("array-field-overwrite", "Owner o=new() { Values=Make(1) }; o.Values=Make(7); return o.Values[0];", 7, 2);
        yield return Case("array-field-move-restore", "Owner o=new() { Values=Make(1),Tag=8 }; int[] a=o.Values; o.Values=Make(7); return a[0]+o.Values[0]+o.Tag;", 16, 2);
        yield return Case("array-field-partial-init", "Owner o; o.Values=Make(7); o.Tag=8; return o.Values[0]+o.Tag;", 15, 1);
        yield return Case("array-element-last-use", "int[] a=Make(1); ref int r=ref a[1]; r=7; int x=r; a=Make(8); return x+a[0];", 15, 2);
        yield return Case("array-index-read-length", "int[] a=Make(7); return a[a.Length-1];", 9, 1);
        yield return Case("array-ref-index-snapshot", "int[] a=Make(1); int i=0; ref int r=ref a[i]; i=1; r=7; return a[0]*10+i;", 71, 1);
        yield return Case("array-two-phase-snapshot", "int[] a=Make(1); Set(ref a[1],Sum(in a)); return a[1];", 6, 1);
        yield return Case("array-initializer-order", "int n=0; int[] a={ Digit(ref n,1),Digit(ref n,2),Digit(ref n,3) }; return n+a[0]+a[2];", 127, 1);
    }

    private static object[] Case(string name,string body,int expected,int allocations) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()
    {
        foreach (var item in All()) foreach (var optimize in new[] { false,true }) yield return [.. item,optimize];
    }

    public static string Source(string body) => """
        public struct Point { public int X; public int Y; }
        public struct Owner { public int[] Values; public int Tag; }
        public class Holder { public Owner Value; }
        public static class Program
        {
            static int[] Make(int n) => new[] { n,n+1,n+2 };
            static int[] Pass(int[] a) => a;
            static int Consume(int[] a) => a[0];
            static int Sum(in int[] a) { int sum=0; for(int i=0;i<a.Length;i++) sum+=a[i]; return sum; }
            static void Replace(ref int[] a,int n) { a=Make(n); }
            static ref int[] Identity(ref int[] a) => ref a;
            static ref readonly int[] Freeze(in int[] a) => ref a;
            static ref int Scalar(ref int n) => ref n;
            static void Set(ref int n,int value) { n=value; }
            static int Next(ref int n) { int old=n; n++; return old; }
            static int Digit(ref int n,int value) { n=n*10+value; return value; }
            static int ReplaceIndex(ref int[] a) { a=Make(7); return 0; }
            public static int Main()
        """ + " { " + body + " } }";
}
