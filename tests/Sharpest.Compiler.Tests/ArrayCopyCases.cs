namespace Sharpest.Compiler.Tests;

public static class ArrayCopyCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("full", "int[] a={3,5,7}; var b=a[..]; a[0]=11; b[1]=13; return b[0]+a[1]+b[1]+a[0];",32,2);
        yield return Case("middle", "int[] a={3,5,7,9}; var b=a[1..^1]; return b.Length+b[0]+b[^1];",14,2);
        yield return Case("from-end-both", "int[] a={3,5,7,9}; var b=a[^3..^1]; return b.Length+b[0]+b[1];",14,2);
        yield return Case("omitted-start", "int[] a={3,5,7}; return a[..2][^1];",5,2);
        yield return Case("omitted-end", "int[] a={3,5,7}; return a[1..][^1];",7,2);
        yield return Case("parenthesized", "int[] a={3,5,7}; return a[(1..(^0))][0];",5,2);
        yield return Case("empty-at-end", "int[] a={3}; return a[^0..].Length+a[0];",3,1);
        yield return Case("empty-middle", "int[] a={3,5,7}; return a[1..1].Length+a[^1];",7,1);
        yield return Case("empty-array", "int[] a=new int[0]; return a[..].Length+a[^0..^0].Length;",0,0);
        yield return Case("self-replacement", "int[] a={3,5,7,9}; a=a[1..]; return a.Length+a[^1];",12,2);
        yield return Case("nested", "int[] a={3,5,7,9}; var b=a[1..][1..]; return b.Length+b[0];",9,3);
        yield return Case("temporary", "var b=Make()[1..]; return b[0]+b.Length;",8,2);
        yield return Case("return-local", "var b=CopyLocal(); return b[0]+b.Length;",8,2);
        yield return Case("return-parameter", "int[] a={3,5,7,9}; var b=Copy(in a); a=new int[]{11}; return b[^1]+a[0];",20,3);
        yield return Case("in-array", "int[] a={3,5,7}; return CopyIn(in a)[^1];",7,2);
        yield return Case("generic", "int[] a={3,5,7}; return Clone<int>(a)[^1];",7,2);
        yield return Case("field", "Box x=new(){Values=new int[]{3,5,7}}; var b=x.Values[1..]; x.Values=new int[]{11}; return b[0]+x.Values[0];",16,3);
        yield return Case("readonly-field", "var x=new ReadonlyBox(new int[]{3,5,7}); return x.Values[1..][^1];",7,2);
        yield return Case("loop", "int[] a={3,5}; int sum=0; for(int i=0;i<3;i++){var b=a[..]; b[0]=i; sum+=b[0]+b[1];} return sum+a[0];",21,4);
        yield return Case("discard", "int[] a={3,5}; var unused=a[..]; return a[1];",5,2);
        yield return Case("endpoint-order", "int[] a={3,5,7,9}; int order=0; var b=a[Stamp(ref order,1,1)..^Stamp(ref order,2,1)]; return order*100+b[0]*10+b[^1];",1257,2);
        yield return Case("endpoint-snapshot", "int[] a={3,5,7,9}; int i=1; var b=a[i..(i=3)]; return b.Length*100+b[0]*10+i;",253,2);
        yield return Case("receiver-once", "int order=0; var b=MakeOnce(ref order)[Stamp(ref order,2,1)..Stamp(ref order,3,3)]; return order*100+b[0]*10+b[1];",12357,2);
        yield return Case("index-read", "int[] a={3,5,7}; return a[^1]+a[^3];",10,1);
        yield return Case("index-write", "int[] a={3,5}; a[^1]=7; a[^2]+=11; return a[0]+a[^1];",21,1);
        yield return Case("index-ref", "int[] a={3,5}; ref int r=ref a[^1]; r=7; return r+a[0];",10,1);
        yield return Case("index-once", "int order=0; int x=MakeOnce(ref order)[^Stamp(ref order,2,1)]; return order*100+x;",1209,1);
        yield return Case("index-owning-element", "Leaf[] a={new(){Value=3},new(){Value=5}}; a[^1].Value=7; return a[^1].Value+a[^2].Value;",10,3);
        yield return Case("copy-byte", "byte[] a={0,128,255}; return a[1..][^1]+a[1..][0];",383,3);
        yield return Case("copy-char", "char[] a={(char)0,(char)55296,(char)65535}; var b=a[..]; return b[1]+b[^1];",120831,2);
        yield return Case("copy-nullable", "bool?[] a={null,true,false}; var b=a[..]; return !b[0].HasValue&&b[1].Value&&!b[^1].Value?7:0;",7,2);
        yield return Case("copy-struct", "Pair[] a={new(){Tag=255,Flag=true,X=7}}; var b=a[..]; b[0].X=11; return a[0].X+b[0].X+b[0].Tag+(b[0].Flag?1:0);",274,2);
        yield return Case("copy-enum", "Code[] a={(Code)37,Code.One}; var b=a[..]; return (int)b[0]+(int)b[^1];",38,2);
        yield return Case("zero-sized", "Empty[] a=new Empty[3]; var b=a[1..]; b[^1]=new(); return a.Length+b.Length;",5,0);
        yield return Case("list-prefix", "List<int> a=new(7); a.Add(3); a.Add(5); var b=a.ToArray(); a.Add(7); b[0]=11; return b.Length+b[0]+b[1]+a[0]+a.Count;",24,2);
        yield return Case("list-empty-capacity", "List<int> a=new(7); var b=a.ToArray(); return b.Length+a.Count;",0,1);
        yield return Case("list-empty", "List<int> a=new(); return a.ToArray().Length;",0,0);
        yield return Case("list-temporary", "var b=MakeList().ToArray(); return b.Length+b[^1];",9,2);
        yield return Case("list-generic", "List<int> a=new(4); a.Add(7); var b=CloneList<int>(in a); a[0]=11; return b[0]+a[0];",18,2);
        yield return Case("list-in", "List<int> a=new(4); a.Add(7); return CopyListIn(in a)[0]+a.Count;",8,2);
        yield return Case("list-independent", "List<int> a=new(4); a.Add(7); var b=a.ToArray(); a=new(2); a.Add(11); return b[0]+a[0];",18,3);
        yield return Case("list-zero-sized", "List<Empty> a=new(7); a.Add(new()); a.Add(new()); var b=a.ToArray(); return a.Count+b.Length;",4,0);
        yield return Case("list-nullable", "List<bool?> a=new(5); a.Add(null); a.Add(true); a.Add(false); var b=a.ToArray(); return !b[0].HasValue&&b[1].Value&&!b[2].Value?7:0;",7,2);
        yield return Case("list-struct", "List<Pair> a=new(5); a.Add(new(){Tag=2,Flag=true,X=7}); var b=a.ToArray(); a[0]=new(){X=11}; return b[0].X+a[0].X+b[0].Tag;",20,2);
        yield return Case("user-method", "Faux f=new(); return f.ToArray();",7,0);
    }

    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];

    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        public struct Empty {}
        public struct Pair { public byte Tag; public bool Flag; public int X; }
        public struct Box { public int[] Values; }
        public readonly struct ReadonlyBox { public readonly int[] Values; public ReadonlyBox(int[] values){Values=values;} }
        public enum Code : byte { One=1 }
        public struct Faux { public int ToArray()=>7; }
        public class Leaf { public int Value; }
        public struct Entry { public Leaf Value; }
        public static class Program {
            static int[] Make()=>new int[]{3,5,7,9};
            static int[] MakeOnce(ref int order){order=order*10+1;return Make();}
            static int Stamp(ref int order,int digit,int value){order=order*10+digit;return value;}
            static int[] CopyLocal(){int[] a={3,5,7,9}; return a[1..];}
            static int[] Copy(in int[] a)=>a[1..];
            static int[] CopyIn(in int[] a)=>a[1..];
            static T[] Clone<T>(T[] a) where T:unmanaged=>a[..];
            static T[] CloneList<T>(in List<T> a) where T:unmanaged=>a.ToArray();
            static int[] CopyListIn(in List<int> a)=>a.ToArray();
            static List<int> MakeList(){List<int> a=new(7);a.Add(3);a.Add(7);return a;}
            static int Replace(ref int[] a){a=new int[]{11};return 0;}
            static int Divide(int value)=>1/value;
            public static int Main(){
        """+body+"}}";

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("int[] a={3,5,7};var b=a[1..];return b[0];"),["a1:12","a2:8","d2","d1"]);
        yield return (Source("List<int> a=new(7);a.Add(3);a.Add(5);var b=a.ToArray();return b[0];"),["a1:28","a2:8","d2","d1"]);
        yield return (Source("var b=Make()[1..];return b[0];"),["a1:16","a2:12","d1","d2"]);
        yield return (Source("int[] a={3};var b=a[^0..];return b.Length;"),["a1:4","d1"]);
        yield return (Source("int[] a={3,5,7,9};a=a[1..];return a[0];"),["a1:16","a2:12","d1","d2"]);
        yield return (Source("List<int> a=new(7);var b=a.ToArray();return b.Length;"),["a1:28","d1"]);
        yield return (Source("Empty[] a=new Empty[3];var b=a[1..];return b.Length;"),[]);
        yield return (Source("List<Empty> a=new(7);a.Add(new());var b=a.ToArray();return b.Length;"),[]);
    }
}
