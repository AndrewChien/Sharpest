namespace Sharpest.Compiler.Tests;

public static class SpanToArrayCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("mutable-independent", "int[] a={3,5,7}; Span<int> s=a; int[] b=s.ToArray(); s[0]=11; b[1]=13; return b[0]+s[1]+b[1]+s[0];", 32, 2);
        yield return Case("readonly-survives-source-replacement", "int[] a={3,5,7}; ReadOnlySpan<int> s=a; var b=s.ToArray(); a=new int[]{11}; return b[2]+a[0];", 18, 3);
        yield return Case("source-still-borrowed", "int[] a={3,5,7}; ReadOnlySpan<int> s=a; var b=s.ToArray(); b[0]=11; return s[0]+b[0];", 14, 2);
        yield return Case("slice-offset", "int[] a={3,5,7,9}; var b=a.AsSpan(1,2).ToArray(); return b.Length+b[0]+b[1];", 14, 2);
        yield return Case("nested-range", "int[] a={3,5,7,9}; ReadOnlySpan<int> s=a; var b=s[1..^0][1..].ToArray(); return b.Length+b[0]+b[1];", 18, 2);
        yield return Case("empty-at-end", "int[] a={3,5,7}; var b=a.AsSpan(3,0).ToArray(); return b.Length+a[2];", 7, 1);
        yield return Case("empty-source", "int[] a=new int[0]; ReadOnlySpan<int> s=a; return s.ToArray().Length;", 0, 0);
        yield return Case("static-empty", "return ReadOnlySpan<int>.Empty.ToArray().Length;", 0, 0);
        yield return Case("static-empty-mutable", "return Span<char>.Empty.ToArray().Length;", 0, 0);
        yield return Case("condition-first", "int[] a={3,5}; int[] b={7,9}; ReadOnlySpan<int> x=a; ReadOnlySpan<int> y=b; var c=(Choose()?x:y).ToArray(); return c[0]+c.Length;", 5, 3);
        yield return Case("condition-second", "int[] a={3,5}; int[] b={7,9}; ReadOnlySpan<int> x=a; ReadOnlySpan<int> y=b; var c=(Choose()?y:x).ToArray(); return c[0]+c.Length;", 9, 3);
        yield return Case("returned-multiple-sources", "int[] a={3,5}; int[] b={7,9}; var c=Pick(a,b,true).ToArray(); a=new int[]{11}; b=new int[]{13}; return c[0]+a[0]+b[0];", 33, 5);
        yield return Case("receiver-once", "int[] a={3,5,7}; int calls=0; var b=Once(a,ref calls).ToArray(); return b[0]*10+calls;", 51, 2);
        yield return Case("local-source-return", "var a=CopyLocal(); return a[0]+a[1]+a.Length;", 10, 2);
        yield return Case("temporary-source", "var a=Make().AsSpan(1).ToArray(); return a[0]+a.Length;", 7, 2);
        yield return Case("struct-value-independence", "Pair[] a={new Pair{Tag=2,Flag=true,X=7}}; Span<Pair> s=a; var b=s.ToArray(); s[0].X=11; b[0].Tag=3; return b[0].X+a[0].X+a[0].Tag+(b[0].Flag?1:0);", 21, 2);
        yield return Case("bool-representation", "bool[] a={false,true,false}; Span<bool> s=a; var b=s.ToArray(); b[0]=true; return !a[0]&&b[0]&&b[1]&&!b[2]?7:0;", 7, 2);
        yield return Case("nullable-bool-representation", "bool?[] a={null,true,false}; ReadOnlySpan<bool?> s=a; var b=s.ToArray(); return !b[0].HasValue&&b[1].Value&&!b[2].Value?7:0;", 7, 2);
        yield return Case("byte-representation", "byte[] a={0,128,255}; ReadOnlySpan<byte> s=a; var b=s.ToArray(); return b[1]+b[2];", 383, 2);
        yield return Case("char-code-units", "char[] a={(char)0,(char)55296,(char)65535}; ReadOnlySpan<char> s=a; var b=s.ToArray(); return b[1]+b[2]+b[0];", 120831, 2);
        yield return Case("enum-open-values", "Code[] a={(Code)37,Code.One}; ReadOnlySpan<Code> s=a; var b=s.ToArray(); return (int)b[0]+(int)b[1];", 38, 2);
        yield return Case("view-field", "int[] a={3,5,7}; var w=new Window(a); var b=w.Copy(); a=new int[]{11}; return b[1]+a[0];", 16, 3);
        yield return Case("list-valid-prefix", "System.Collections.Generic.List<int> a=new(7); a.Add(3); a.Add(5); var b=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a).ToArray(); a.Add(7); return b.Length+b[0]+b[1]+a.Count;", 13, 2);
        yield return Case("discard-result", "int[] a={3,5}; a.AsSpan().ToArray(); return a[1];", 5, 2);
        yield return Case("loop-independent-results", "int[] a={3,5}; int sum=0; for(int i=0;i<3;i++){var b=a.AsSpan().ToArray(); b[0]=i; sum+=b[0]+b[1];} return sum+a[0];", 21, 4);
        yield return Case("user-method-keeps-resolution", "Faux f=new(); return f.ToArray();", 7, 0);
    }

    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    public static string Source(string body)=>"""
        using System;
        public struct Pair { public byte Tag; public bool Flag; public int X; }
        public enum Code : byte { One=1 }
        public readonly ref struct Window {
            public readonly ReadOnlySpan<int> Values;
            public Window(ReadOnlySpan<int> values){Values=values;}
            public int[] Copy()=>Values.ToArray();
        }
        public struct Faux { public int ToArray()=>7; }
        public class Leaf { public int Value; }
        public struct Entry { public Leaf Value; }
        public static class Program {
            static bool Choose()=>true;
            static int[] Make()=>new int[]{3,5,7};
            static int[] CopyLocal(){int[] a={3,5}; ReadOnlySpan<int> s=a; return s.ToArray();}
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool second){if(second)return b[1..]; return a;}
            static ReadOnlySpan<int> Once(ReadOnlySpan<int> s,ref int calls){calls++;return s[1..];}
            public static int Main(){
        """+body+"}}";

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("int[] a={3,5,7}; var b=a.AsSpan(1,2).ToArray(); return b[0]+b[1];"),["a1:12","a2:8","d2","d1"]);
        yield return (Source("int[] a={3}; var b=a.AsSpan(1,0).ToArray(); return b.Length;"),["a1:4","d1"]);
        yield return (Source("return ReadOnlySpan<int>.Empty.ToArray().Length;"),[]);
        yield return (Source("var b=CopyLocal(); return b[0];"),["a1:8","a2:8","d1","d2"]);
        yield return (Source("int[] a={3}; a.AsSpan().ToArray(); return a[0];"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("bool[] a={false,true}; var b=a.AsSpan().ToArray(); return b[1]&&!b[0]?7:0;"),["a1:2","a2:2","d2","d1"]);
        yield return (Source("Pair[] a={new Pair{Tag=2,Flag=true,X=7}}; var b=a.AsSpan().ToArray(); b[0].X=11; return a[0].X+b[0].X;"),["a1:8","a2:8","d2","d1"]);
        yield return (Source("bool?[] a={null,true,false}; var b=a.AsSpan().ToArray(); return !b[0].HasValue&&b[1].Value&&!b[2].Value?7:0;"),["a1:3","a2:3","d2","d1"]);
        yield return (Source("System.Collections.Generic.List<int> a=new(7); a.Add(3); a.Add(5); var b=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a).Slice(1).ToArray(); return b[0]+b.Length;"),["a1:28","a2:4","d2","d1"]);
    }
}
