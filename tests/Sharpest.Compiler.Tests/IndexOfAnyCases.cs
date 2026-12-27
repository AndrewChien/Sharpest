namespace Sharpest.Compiler.Tests;

public static class IndexOfAnyCases
{
    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> All()
    {
        yield return Case("first-of-either","int[] a={9,5,3,5};return a.AsSpan().IndexOfAny(3,5);",1,1);
        yield return Case("first-needle","int[] a={9,3,5};ReadOnlySpan<int> s=a;return s.IndexOfAny(3,5);",1,1);
        yield return Case("same-needles","int[] a={9,3,3};return a.AsSpan().IndexOfAny(3,3);",1,1);
        yield return Case("miss","int[] a={1,257,65537};return a.AsSpan().IndexOfAny(2,3)+1;",0,1);
        yield return Case("int-high-bits","int[] a={1,257,-2147483648,2147483647};return a.AsSpan().IndexOfAny(-2147483648,2147483647);",2,1);
        yield return Case("byte","byte[] a={1,128,255};ReadOnlySpan<byte> s=a;return s.IndexOfAny((byte)255,(byte)128);",1,1);
        yield return Case("char","char[] a={(char)1,(char)257,(char)55296,(char)65535};return a.AsSpan().IndexOfAny((char)65535,(char)55296);",2,1);
        yield return Case("char-nul","char[] a={'x',(char)0,'y'};return a.AsSpan().IndexOfAny((char)0,'y');",1,1);
        yield return Case("bool","bool[] a={false,false,true,false};return a.AsSpan().IndexOfAny(true,true);",2,1);
        yield return Case("byte-shared-tail-offsets","byte[] a=new byte[35];for(int i=0;i<a.Length;i++)a[i]=129;a[31]=255;a[34]=0;ReadOnlySpan<byte> s=a;return s.IndexOfAny((byte)0,(byte)255)+s[32..].IndexOfAny((byte)0,(byte)255)*10+s[16..34].IndexOfAny((byte)255,(byte)255);",66,1);
        yield return Case("bool-shared-tail-offsets","bool[] a=new bool[35];a[34]=true;ReadOnlySpan<bool> s=a;return s.IndexOfAny(true,true)+s[32..].IndexOfAny(true,true)*10+s.IndexOfAny(true,false);",54,1);
        yield return Case("empty-static","return ReadOnlySpan<int>.Empty.IndexOfAny(3,5)+1;",0,0);
        yield return Case("empty-at-end","int[] a={3,5};return a.AsSpan(2).IndexOfAny(3,5)+1;",0,1);
        yield return Case("offset","int[] a={3,9,5,3};ReadOnlySpan<int> s=a;return s[1..^1].IndexOfAny(3,5);",1,1);
        yield return Case("order-once","int[] a={3};int calls=0;int found=Once(a,ref calls).IndexOfAny(Needle(ref calls,2),Needle(ref calls,3));return found==0?calls:0;",123,1);
        yield return Case("order-even-empty","int calls=0;int found=Once(ReadOnlySpan<int>.Empty,ref calls).IndexOfAny(Needle(ref calls,2),Needle(ref calls,3));return found==-1?calls:0;",123,0);
        yield return Case("order-even-first-hit","int[] a={2};int calls=0;int found=Once(a,ref calls).IndexOfAny(Needle(ref calls,2),Needle(ref calls,3));return found==0?calls:0;",123,1);
        yield return Case("named","int[] a={3};return a.AsSpan().IndexOfAny(value0:3,value1:5);",0,1);
        yield return Case("named-then-positional","int[] a={3};return a.AsSpan().IndexOfAny(value0:3,5);",0,1);
        yield return Case("positional-then-named","int[] a={3};return a.AsSpan().IndexOfAny(3,value1:5);",0,1);
        yield return Case("reversed-names-order","int[] a={2};int calls=0;int found=Once(a,ref calls).IndexOfAny(value1:Needle(ref calls,2),value0:Needle(ref calls,3));return found==0?calls:0;",123,1);
        yield return Case("temporary-owner","return Make().AsSpan().IndexOfAny(9,5);",1,1);
        yield return Case("returned-view","int[] a={3};int[] b={9,5};return Pick(a,b,true).IndexOfAny(3,5);",1,2);
        yield return Case("conditional-view","int[] a={3};int[] b={9,5};ReadOnlySpan<int> x=a;ReadOnlySpan<int> y=b;return (Choose()?y:x).IndexOfAny(3,5);",1,2);
        yield return Case("ref-struct-field","int[] a={9,5};var w=new Window(a);int found=w.Find();a[0]=7;return found+a[0];",8,1);
        yield return Case("list-prefix","List<int> a=new(16);a.Add(9);a.Add(5);int found=CollectionsMarshal.AsSpan(a).IndexOfAny(0,5);a.Add(3);return found+a.Count;",4,1);
        yield return Case("discard-result","int[] a={3};Span<int> s=a;s.IndexOfAny(3,5);a[0]=7;return a[0];",7,1);
        yield return Case("loop-permissions","int[] a={0};int count=0;for(int i=0;i<3;i++){a[0]=i;if(a.AsSpan().IndexOfAny(i,i)==0)count++;}return count;",3,1);
        yield return Case("user-method","Faux f=new();return f.IndexOfAny(3,5);",8,0);
        foreach(var (type,fill,one,two) in new[]{("int","257","-2147483648","2147483647"),("char","(char)257","(char)55296","(char)65535"),("byte","(byte)128","(byte)0","(byte)255"),("bool","false","true","true")})
            yield return Case(type+"-every-position",$$"""
                for(int length=0;length<=67;length++){
                    {{type}}[] a=new {{type}}[length+2];for(int j=0;j<a.Length;j++)a[j]={{fill}};
                    ReadOnlySpan<{{type}}> s=a.AsSpan(1,length);
                    if(s.IndexOfAny({{one}},{{two}})!=-1)return 1;
                    for(int i=0;i<length;i++){
                        a[i+1]={{one}};
                        if(a.AsSpan(1,length).IndexOfAny({{one}},{{two}})!=i)return 2;
                        a[i+1]={{two}};
                        if(a.AsSpan(1,length).IndexOfAny({{one}},{{two}})!=i)return 3;
                        a[i+1]={{fill}};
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
        public struct Faux { public int IndexOfAny(int value0,int value1)=>value0+value1; }
        public readonly ref struct Window {
            private readonly ReadOnlySpan<int> data;
            public Window(ReadOnlySpan<int> source){data=source;}
            public int Find()=>data.IndexOfAny(3,5);
        }
        public static class Program {
            static bool Choose()=>true;
            static int[] Make()=>new int[]{3,5};
            static ReadOnlySpan<int> Once(ReadOnlySpan<int> source,ref int calls){calls=calls*10+1;return source;}
            static int Needle(ref int calls,int digit){calls=calls*10+digit;return digit;}
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a,ReadOnlySpan<int> b,bool second){if(second)return b;return a;}
            static int Replace(ref int[] value){value=new int[]{3};return 3;}
            static int Mutate(Span<int> value){value[0]=7;return 7;}
            public static int Main(){
        """+body+"}}";
    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("return ReadOnlySpan<int>.Empty.IndexOfAny(3,5)+1;"),[]);
        yield return (Source("return Make().AsSpan().IndexOfAny(3,5);"),["a1:8","d1"]);
        yield return (Source("int[] a={9,3};return a.AsSpan().IndexOfAny(3,5);"),["a1:8","d1"]);
        yield return (Source("byte[] a=new byte[17];a[16]=255;return a.AsSpan().IndexOfAny((byte)255,(byte)255);"),["a1:17","d1"]);
        yield return (Source("bool[] a=new bool[17];a[16]=true;return a.AsSpan().IndexOfAny(true,true);"),["a1:17","d1"]);
    }
}
