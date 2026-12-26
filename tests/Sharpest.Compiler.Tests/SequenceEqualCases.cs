namespace Sharpest.Compiler.Tests;

public static class SequenceEqualCases
{
    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> All()
    {
        yield return Case("int-equal","int[] a={-1,0,2147483647};int[] b={-1,0,2147483647};return a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("int-full-bits","int[] a={1};int[] b={257};return !a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("byte","byte[] a={0,128,255};byte[] b={0,128,255};ReadOnlySpan<byte> s=a;return s.SequenceEqual(b)?7:0;",7,2);
        yield return Case("char-full-code-units","char[] a={(char)0,(char)55296,(char)65535};char[] b={(char)0,(char)55296,(char)65535};return a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("char-high-byte","char[] a={(char)1};char[] b={(char)257};return !a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("bool","bool[] a={false,true};bool[] b={false,true};return a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("bool-different","bool[] a={false,true};bool[] b={true,true};return !a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("different-length","int[] a={3};int[] b={3,5};return !a.AsSpan().SequenceEqual(b)?7:0;",7,2);
        yield return Case("empty-static","return ReadOnlySpan<char>.Empty.SequenceEqual(ReadOnlySpan<char>.Empty)?7:0;",7,0);
        yield return Case("empty-array","int[] a=new int[0];int[] b=new int[0];return a.AsSpan().SequenceEqual(b)?7:0;",7,0);
        yield return Case("empty-to-nonempty","int[] a={3};return !ReadOnlySpan<int>.Empty.SequenceEqual(a)?7:0;",7,1);
        yield return Case("nonempty-to-empty","int[] a={3};return !a.AsSpan().SequenceEqual(ReadOnlySpan<int>.Empty)?7:0;",7,1);
        yield return Case("empty-at-end","int[] a={3};int[] b={5};return a.AsSpan(1).SequenceEqual(b.AsSpan(1))?7:0;",7,2);
        yield return Case("offsets","int[] a={1,3,5,7};int[] b={9,9,3,5};ReadOnlySpan<int> s=a;return s[1..^1].SequenceEqual(b.AsSpan(2))?7:0;",7,2);
        yield return Case("same-mutable-view","int[] a={3,5};Span<int> s=a;bool same=s.SequenceEqual(s);a[0]=7;return same?a[0]:0;",7,1);
        yield return Case("shared-readonly-overlap","int[] a={3,3,3};ReadOnlySpan<int> s=a;return s[..2].SequenceEqual(s[1..])?7:0;",7,1);
        yield return Case("readonly-aliases","int[] a={3};ReadOnlySpan<int> x=a;ReadOnlySpan<int> y=a;bool same=x.SequenceEqual(y);a[0]=7;return same?a[0]:0;",7,1);
        yield return Case("order-once","int[] a={3};int[] b={3};int calls=0;bool same=Once(a,ref calls,1).SequenceEqual(Once(b,ref calls,2));return same?calls:0;",12,2);
        yield return Case("order-on-length-mismatch","int[] a={3};int[] b={3,5};int calls=0;bool same=Once(a,ref calls,1).SequenceEqual(Once(b,ref calls,2));return !same?calls:0;",12,2);
        yield return Case("temporary-both","return Make().AsSpan().SequenceEqual(Make())?7:0;",7,2);
        yield return Case("returned-source","int[] a={3};int[] b={5};int[] c={5};return Pick(a,b,true).SequenceEqual(c)?7:0;",7,3);
        yield return Case("conditional-source","int[] a={3};int[] b={5};int[] c={3};ReadOnlySpan<int> x=a;ReadOnlySpan<int> y=b;return (Choose()?x:y).SequenceEqual(c)?7:0;",7,3);
        yield return Case("ref-struct-field","int[] a={3};int[] b={3};var w=new Window(a);bool same=w.Equal(b);a[0]=7;return same?a[0]:0;",7,2);
        yield return Case("list-prefix","List<int> a=new(7);a.Add(3);int[] b={3};bool same=CollectionsMarshal.AsSpan(a).SequenceEqual(b);a.Add(5);return same?a.Count:0;",2,2);
        yield return Case("named-other","int[] a={3};int[] b={3};return a.AsSpan().SequenceEqual(other:b)?7:0;",7,2);
        yield return Case("discard-result","int[] a={3};Span<int> s=a;s.SequenceEqual(s);a[0]=7;return a[0];",7,1);
        yield return Case("loop-permissions","int[] a={0};int[] b={0};int count=0;for(int i=0;i<3;i++){a[0]=i;b[0]=i;if(a.AsSpan().SequenceEqual(b))count++;}return count;",3,2);
        yield return Case("user-method","Faux value=new();return value.SequenceEqual(7);",7,0);
    }
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public struct Pair { public byte Tag;public int Value; }
        public class Leaf { public int Value; }
        public struct Faux { public int SequenceEqual(int other)=>other; }
        public readonly ref struct Window {
            private readonly ReadOnlySpan<int> data;
            public Window(ReadOnlySpan<int> value){data=value;}
            public bool Equal(ReadOnlySpan<int> other)=>data.SequenceEqual(other);
        }
        public static class Program {
            static bool Choose()=>true;
            static int[] Make()=>new int[]{3,5};
            static ReadOnlySpan<int> Once(ReadOnlySpan<int> value,ref int calls,int digit){calls=calls*10+digit;return value;}
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool second){if(second)return b;return a;}
            static ReadOnlySpan<int> Replace(ref int[] value){value=new int[]{3};return value;}
            static ReadOnlySpan<int> Mutate(Span<int> value){value[0]=7;return value;}
            public static int Main(){
        """+body+"}}";
    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("int[] a={3};int[] b={3};return a.AsSpan().SequenceEqual(b)?7:0;"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("char[] a=new char[0];return a.AsSpan().SequenceEqual(ReadOnlySpan<char>.Empty)?7:0;"),[]);
        yield return (Source("int[] a={3};ReadOnlySpan<int> s=a;return s.SequenceEqual(s)?7:0;"),["a1:4","d1"]);
        yield return (Source("return Make().AsSpan().SequenceEqual(Make())?7:0;"),["a1:8","a2:8","d2","d1"]);
    }
}
