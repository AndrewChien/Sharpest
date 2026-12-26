namespace Sharpest.Compiler.Tests;

public static class SpanCopyCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("mutable-exact", "int[] a={3,5}; int[] b={7,9}; Span<int> s=a; s.CopyTo(b); return a[1]+b[0]+b[1];",13,2);
        yield return Case("readonly-tail-preserved", "int[] a={3,5}; int[] b={7,9,11}; ReadOnlySpan<int> s=a; s.CopyTo(b); return b[0]+b[1]+b[2];",19,2);
        yield return Case("try-exact", "int[] a={3,5}; int[] b={7,9}; return a.AsSpan().TryCopyTo(b)?b[0]+b[1]:0;",8,2);
        yield return Case("try-insufficient-unchanged", "int[] a={3,5}; int[] b={7}; bool ok=a.AsSpan().TryCopyTo(b); return !ok&&b[0]==7&&a[1]==5?13:0;",13,2);
        yield return Case("try-short-slice-unchanged", "int[] a={3,5}; int[] b={7,9,11}; bool ok=a.AsSpan().TryCopyTo(b.AsSpan(1,1)); return !ok?b[0]+b[1]+b[2]:0;",27,2);
        yield return Case("slice-offsets", "int[] a={3,5,7,9}; int[] b={11,13,17,19}; a.AsSpan(1,2).CopyTo(b.AsSpan(1,2)); return b[0]+b[1]+b[2]+b[3];",42,2);
        yield return Case("range-offsets", "int[] a={3,5,7,9}; int[] b={11,13,17,19}; ReadOnlySpan<int> s=a; s[1..^1].CopyTo(b.AsSpan()[2..]); return b[0]+b[1]+b[2]+b[3];",36,2);
        yield return Case("self-copy", "int[] a={3,5,7}; Span<int> s=a; s.CopyTo(s); return s[0]+s[1]+s[2];",15,1);
        yield return Case("self-try", "int[] a={3,5,7}; Span<int> s=a; return s.TryCopyTo(s)?s[0]+s[2]:0;",10,1);
        yield return Case("empty-static", "Span<char>.Empty.CopyTo(Span<char>.Empty); return ReadOnlySpan<char>.Empty.TryCopyTo(Span<char>.Empty)?7:0;",7,0);
        yield return Case("empty-to-nonempty", "int[] b={7,9}; ReadOnlySpan<int>.Empty.CopyTo(b); return b[0]+b[1];",16,1);
        yield return Case("nonempty-to-empty", "int[] a={3}; return !a.AsSpan().TryCopyTo(Span<int>.Empty)?7:0;",7,1);
        yield return Case("empty-at-end", "int[] a={3}; int[] b={7}; a.AsSpan(1).CopyTo(b.AsSpan(1)); return b[0]+a[0];",10,2);
        yield return Case("source-once-before-target", "int[] a={3,5}; int[] b={7,9}; int calls=0; SourceOnce(a,ref calls).CopyTo(TargetOnce(b,ref calls)); return calls+b[0]+b[1];",20,2);
        yield return Case("try-both-once-on-failure", "int[] a={3,5}; int[] b={7}; int calls=0; bool ok=SourceOnce(a,ref calls).TryCopyTo(TargetOnce(b,ref calls)); return !ok?calls+b[0]:0;",19,2);
        yield return Case("temporary-source", "int[] b={7,9}; Make().AsSpan(1).CopyTo(b); return b[0]+b[1];",12,2);
        yield return Case("temporary-target", "int[] a={3}; a.AsSpan().CopyTo(Make().AsSpan()); return a[0];",3,2);
        yield return Case("returned-source", "int[] a={3,5}; int[] b={7,9}; int[] c={11}; Pick(a,b,true).CopyTo(c); return c[0];",9,3);
        yield return Case("conditional-source", "int[] a={3}; int[] b={5}; int[] c={7}; ReadOnlySpan<int> x=a; ReadOnlySpan<int> y=b; (Choose()?x:y).CopyTo(c); return c[0];",3,3);
        yield return Case("conditional-target", "int[] a={3}; int[] b={5}; int[] c={7}; Span<int> x=b; Span<int> y=c; a.AsSpan().CopyTo(Choose()?x:y); return b[0]+c[0];",10,3);
        yield return Case("copy-struct", "Pair[] a={new Pair{Tag=2,Flag=true,X=7}}; Pair[] b={new Pair{Tag=3,Flag=false,X=11}}; a.AsSpan().CopyTo(b); b[0].X=13; return a[0].X+b[0].X+b[0].Tag+(b[0].Flag?1:0);",23,2);
        yield return Case("bool", "bool[] a={false,true}; bool[] b={true,false,true}; a.AsSpan().CopyTo(b); return !b[0]&&b[1]&&b[2]?7:0;",7,2);
        yield return Case("nullable-bool", "bool?[] a={null,true,false}; bool?[] b={false,false,true}; a.AsSpan().CopyTo(b); return !b[0].HasValue&&b[1].Value&&!b[2].Value?7:0;",7,2);
        yield return Case("char", "char[] a={(char)0,(char)55296,(char)65535}; char[] b=new char[3]; a.AsSpan().CopyTo(b); return b[0]+b[1]+b[2];",120831,2);
        yield return Case("byte", "byte[] a={0,128,255}; byte[] b={7,7,7}; return a.AsSpan().TryCopyTo(b)?b[0]+b[1]+b[2]:0;",383,2);
        yield return Case("enum", "Code[] a={(Code)37,Code.One}; Code[] b=new Code[2]; a.AsSpan().CopyTo(b); return (int)b[0]+(int)b[1];",38,2);
        yield return Case("view-field-source", "int[] a={3,5}; int[] b={7,9}; var w=new Window(a); w.Copy(b); return b[0]+b[1];",8,2);
        yield return Case("list-prefix-source", "List<int> a=new(7); a.Add(3); a.Add(5); int[] b={7,9,11}; CollectionsMarshal.AsSpan(a).CopyTo(b); return b[0]+b[1]+b[2]+a.Count;",21,2);
        yield return Case("list-prefix-target", "int[] a={3,5}; List<int> b=new(7); b.Add(7); b.Add(9); a.AsSpan().CopyTo(CollectionsMarshal.AsSpan(b)); b.Add(11); return b[0]+b[1]+b[2]+b.Count;",22,2);
        yield return Case("named-destination", "int[] a={3}; int[] b={7}; a.AsSpan().CopyTo(destination:b); return a.AsSpan().TryCopyTo(destination:b)?b[0]:0;",3,2);
        yield return Case("discard-try", "int[] a={3}; int[] b={7}; a.AsSpan().TryCopyTo(b); return b[0];",3,2);
        yield return Case("loop", "int[] a={3}; int[] b={7}; for(int i=0;i<3;i++){a[0]=i;a.AsSpan().CopyTo(b);} return b[0];",2,2);
        yield return Case("user-method", "Faux f=new(); return f.CopyTo(3)+(f.TryCopyTo(7)?5:0);",8,0);
    }

    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public struct Pair { public byte Tag; public bool Flag; public int X; }
        public enum Code:byte { One=1 }
        public class Leaf { public int Value; }
        public struct Entry { public Leaf Value; }
        public readonly ref struct Window {
            public readonly ReadOnlySpan<int> Values;
            public Window(ReadOnlySpan<int> values){Values=values;}
            public void Copy(Span<int> target)=>Values.CopyTo(target);
        }
        public struct Faux { public int CopyTo(int value)=>value; public bool TryCopyTo(int value)=>value==7; }
        public static class Program {
            static bool Choose()=>true;
            static int[] Make()=>new int[]{3,5,7};
            static ReadOnlySpan<int> SourceOnce(ReadOnlySpan<int> source,ref int count){count=count*10+1;return source;}
            static Span<int> TargetOnce(Span<int> target,ref int count){count=count*10+2;return target;}
            static Span<int> Replace(ref int[] target){target=new int[]{11};return target;}
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool second){if(second)return b[1..];return a;}
            public static int Main(){
        """+body+"}}";

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("int[] a={3,5}; int[] b={7,9,11}; a.AsSpan().CopyTo(b); return b[0]+b[1]+b[2];"),["a1:8","a2:12","d2","d1"]);
        yield return (Source("int[] a={3,5}; int[] b={7}; return !a.AsSpan().TryCopyTo(b)&&b[0]==7?7:0;"),["a1:8","a2:4","d2","d1"]);
        yield return (Source("ReadOnlySpan<int>.Empty.CopyTo(Span<int>.Empty); return 7;"),[]);
        yield return (Source("bool[] a={false,true}; bool[] b={true,false}; a.AsSpan().CopyTo(b); return !b[0]&&b[1]?7:0;"),["a1:2","a2:2","d2","d1"]);
        yield return (Source("int[] a={3}; Make().AsSpan().TryCopyTo(a); return a[0];"),["a1:4","a2:12","d2","d1"]);
        yield return (Source("int[] a={3,5}; Span<int> s=a; s.CopyTo(s); return s[1];"),["a1:8","d1"]);
        yield return (Source("List<int> a=new(7); a.Add(3); int[] b={7}; CollectionsMarshal.AsSpan(a).CopyTo(b); return b[0];"),["a1:28","a2:4","d2","d1"]);
    }
}
