namespace Sharpest.Compiler.Tests;

public static class IndexOfCases
{
    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> All()
    {
        yield return Case("first-match","int[] a={9,5,3,5};return a.AsSpan().IndexOf(5);",1,1);
        yield return Case("miss-full-int","int[] a={1,257,65537};return a.AsSpan().IndexOf(2)+1;",0,1);
        yield return Case("int-high-bits","int[] a={0,1,-2147483648,2147483647};ReadOnlySpan<int> s=a;return s.IndexOf(-2147483648)+s.IndexOf(2147483647);",5,1);
        yield return Case("byte","byte[] a={1,128,255,255};return a.AsSpan().IndexOf((byte)255);",2,1);
        yield return Case("char-high-bits","char[] a={(char)1,(char)257,(char)55296,(char)65535};ReadOnlySpan<char> s=a;return s.IndexOf((char)55296)+s.IndexOf((char)65535);",5,1);
        yield return Case("char-nul","char[] a={'x',(char)0,'y'};return a.AsSpan().IndexOf((char)0);",1,1);
        yield return Case("bool-true","bool[] a={false,false,true,false};return a.AsSpan().IndexOf(true);",2,1);
        yield return Case("bool-false","bool[] a={true,true,false,true};ReadOnlySpan<bool> s=a;return s.IndexOf(false);",2,1);
        yield return Case("empty-static","return ReadOnlySpan<int>.Empty.IndexOf(3)+1;",0,0);
        yield return Case("empty-writable","return Span<byte>.Empty.IndexOf((byte)3)+1;",0,0);
        yield return Case("empty-at-end","int[] a={3,5};return a.AsSpan(2).IndexOf(5)+1;",0,1);
        yield return Case("offset","int[] a={5,9,5,3};ReadOnlySpan<int> s=a;return s[1..^1].IndexOf(5);",1,1);
        yield return Case("order-once","int[] a={2};int calls=0;int found=Once(a,ref calls).IndexOf(Needle(ref calls,2));return found==0?calls:0;",12,1);
        yield return Case("order-even-empty","int calls=0;int found=Once(ReadOnlySpan<int>.Empty,ref calls).IndexOf(Needle(ref calls,2));return found==-1?calls:0;",12,0);
        yield return Case("order-on-miss","int[] a={9};int calls=0;int found=Once(a,ref calls).IndexOf(Needle(ref calls,2));return found==-1?calls:0;",12,1);
        yield return Case("named","int[] a={3};return a.AsSpan().IndexOf(value:3);",0,1);
        yield return Case("named-order","int[] a={2};int calls=0;int found=Once(a,ref calls).IndexOf(value:Needle(ref calls,2));return found==0?calls:0;",12,1);
        yield return Case("temporary-owner","return Make().AsSpan().IndexOf(5);",1,1);
        yield return Case("returned-view","int[] a={3};int[] b={9,5};return Pick(a,b,true).IndexOf(5);",1,2);
        yield return Case("conditional-view","int[] a={3};int[] b={9,5};ReadOnlySpan<int> x=a;ReadOnlySpan<int> y=b;return (Choose()?y:x).IndexOf(5);",1,2);
        yield return Case("ref-struct-field","int[] a={9,5};var w=new Window(a);int found=w.Find();a[0]=7;return found+a[0];",8,1);
        yield return Case("list-prefix","List<int> a=new(16);a.Add(9);a.Add(5);int found=CollectionsMarshal.AsSpan(a).IndexOf(0);a.Add(3);return found+a.Count;",2,1);
        yield return Case("discard-result","int[] a={3};Span<int> s=a;s.IndexOf(3);a[0]=7;return a[0];",7,1);
        yield return Case("loop-permissions","int[] a={0};int count=0;for(int i=0;i<3;i++){a[0]=i;if(a.AsSpan().IndexOf(i)==0)count++;}return count;",3,1);
        yield return Case("stack-buffer","Span<byte> s=stackalloc byte[]{1,2,3};return s.IndexOf((byte)3);",2,0);
        yield return Case("user-method","Faux f=new();return f.IndexOf(3);",8,0);
        foreach(var (type,fill,needle) in new[]{("int","257","-2147483648"),("char","(char)257","(char)55296"),("byte","(byte)128","(byte)255"),("bool","false","true")})
            yield return Case(type+"-every-position",$$"""
                for(int length=0;length<=67;length++){
                    {{type}}[] a=new {{type}}[length+2];for(int j=0;j<a.Length;j++)a[j]={{fill}};
                    ReadOnlySpan<{{type}}> s=a.AsSpan(1,length);
                    if(s.IndexOf({{needle}})!=-1)return 1;
                    for(int i=0;i<length;i++){
                        a[i+1]={{needle}};
                        if(a.AsSpan(1,length).IndexOf({{needle}})!=i)return 2;
                        a[length]={{needle}};
                        if(a.AsSpan(1,length).IndexOf({{needle}})!=i)return 3;
                        a[i+1]={{fill}};a[length]={{fill}};
                    }
                }return 0;
                """,0,68);
    }
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public struct Pair { public int Value; }
        public class Leaf { public int Value; }
        public struct Faux { public int IndexOf(int value)=>value+5; }
        public readonly ref struct Window {
            private readonly ReadOnlySpan<int> data;
            public Window(ReadOnlySpan<int> source){data=source;}
            public int Find()=>data.IndexOf(5);
        }
        public static class Program {
            static bool Choose()=>true;
            static int[] Make()=>new int[]{3,5};
            static ReadOnlySpan<int> Once(ReadOnlySpan<int> source,ref int calls){calls=calls*10+1;return source;}
            static int Needle(ref int calls,int digit){calls=calls*10+digit;return digit;}
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool second){if(second)return b;return a;}
            static int Replace(ref int[] value){value=new int[]{3};return 3;}
            static int Mutate(Span<int> value){value[0]=7;return 7;}
            static int Consume(int[] value)=>value.Length;
            public static int Main(){
        """+body+"}}";
    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("return ReadOnlySpan<int>.Empty.IndexOf(3)+1;"),[]);
        yield return (Source("return Make().AsSpan().IndexOf(5);"),["a1:8","d1"]);
        yield return (Source("int[] a={9,3};return a.AsSpan().IndexOf(3);"),["a1:8","d1"]);
        yield return (Source("byte[] a=new byte[17];a[16]=255;return a.AsSpan().IndexOf((byte)255);"),["a1:17","d1"]);
        yield return (Source("bool[] a=new bool[17];a[16]=true;return a.AsSpan().IndexOf(true);"),["a1:17","d1"]);
        yield return (Source("Span<int> s=stackalloc int[]{1,2,3};return s.IndexOf(3);"),[]);
    }
}
