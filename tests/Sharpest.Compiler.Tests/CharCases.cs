namespace Sharpest.Compiler.Tests;

public static class CharCases
{
    public static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        struct Letters { public char A; public char B; }
        struct Mixed { public char A; public int Number; public char B; }
        class Packet { public char Tag; public char[] Data; }
        static class Program
        {
            static char Narrow(int n) => (char)n;
            static char Echo(char n) => n;
            static int Wide(int n) => n;
            static char Read(in char n) => n;
            static void Set(out char n,int value) { n=(char)value; }
            static ref char Identity(ref char n) => ref n;
            static int Next(ref int n) => n++;
            public static int Main()
        """ + " { " + body + " }\n}";

    public static IEnumerable<object[]> All()
    {
        yield return Case("char-boundaries", "char a='\\0',b='中',c='\\ud800',d='\\uffff'; return a+b+c+d;", 140844);
        yield return Case("char-constants", "char a=char.MinValue,b=char.MaxValue; return a+b;", 65535);
        yield return Case("char-default", "char a=default,b=default(char),c=(char)default; return a+b+c;", 0);
        yield return Case("char-runtime-casts", "return Narrow(-1)+Narrow(65536)+Narrow(-2147483648)+Narrow(2147483647);", 131070);
        yield return Case("char-unchecked-casts", "char a=unchecked((char)-1); unchecked { char b=(char)65536; return a+b; }", 65535);
        yield return Case("char-byte-casts", "byte b=255; char c=(char)b; byte d=(byte)'\\u0023'; return c+d;", 290);
        yield return Case("char-unchecked-byte-cast", "byte b=unchecked((byte)'\\uffff'); return b;", 255);
        yield return Case("char-unary", "char c='\\u8000'; return +c + -c + ~c;", -32769);
        yield return Case("char-wide-arithmetic", "char c='\\uffff'; return c+c+c/-2;", 98303);
        yield return Case("char-comparison", "char a='\\u8000',b='\\uffff'; return a<b && a>32767 && b==65535 ? 7 : 0;", 7);
        yield return Case("char-in-temporary", "char c='\\uffff'; return Wide(c)+Read('A');", 65600);
        yield return Case("char-ref-out", "char c; Set(out c,-1); ref char d=ref Identity(ref c); d='中'; return Read(in d);", 20013);
        yield return Case("char-increment-wrap", "char c='\\uffff'; char old=c++; char next=--c; return old+next+c;", 196605);
        yield return Case("char-compound-wrap", "char c='\\ufffe'; c+=(char)3; return c;", 1);
        yield return Case("char-compound-shift", "char c='\\uffff'; int shift=33; c<<=shift; c>>=shift; return c;", 32767);
        yield return Case("char-compound-old-value", "char c='\\ufffe'; c+=(c=(char)2); return c;", 0);
        yield return Case("char-index-once", "char[] a={'A','B'}; int i=0; a[Next(ref i)]+=(char)1; return a[0]+i;", 67);
        yield return Case("char-conditional", "bool f=true; char c=f?'\\uffff':'中'; return Echo(c);", 65535);
        yield return Case("char-conditional-int", "bool f=true; char c='\\uffff'; var n=f?c:65536; return n;", 65535);
        yield return Case("char-array-default", "char[] a=new char[3]; a[1]='\\uffff'; return a[0]+a[1]+a.Length;", 65538);
        yield return Case("char-array-inference", "char[] a=new[]{'中','\\udfff'}; return a[0]+a[1];", 77356);
        yield return Case("char-array-int", "int[] a=new[]{'中',65536}; return a[0]+a[1];", 85549);
        yield return Case("char-span", "char[] a={'A','\\uffff'}; Span<char> s=a; var t=s.Slice(1,1); t[0]++; return a[0]+a[1];", 65);
        yield return Case("char-readonly-iteration", "char[] a={'中','\\uffff'}; ReadOnlySpan<char> s=a; int sum=0; foreach(char c in s) sum+=c; return sum;", 85548);
        yield return Case("char-ref-iteration", "char[] a={'A','\\uffff'}; Span<char> s=a; foreach(ref char c in s) c++; return a[0]+a[1];", 66);
        yield return Case("char-list", "List<char> a=new(1); for(int i=0;i<9;i++) a.Add((char)(i+65527)); char[] b=a.IntoArray(); return b[8];", 65535);
        yield return Case("char-fields", "Mixed a=new() { A='中',Number=7,B='\\uffff' }; Mixed b=a; b.A++; return a.A+b.A+b.B+b.Number;", 105569);
        yield return Case("char-switch", "char c='\\uffff'; return c switch { <'\\u8000'=>1, >= '\\u8000'=>7 };", 7);
        yield return Case("char-switch-capture", "char c='中'; return c switch { 'A'=>0, char n=>Echo(n) };", 20013);
        yield return Case("char-switch-int", "int n=65535; return n switch { '\\uffff'=>7,_=>0 };", 7);
        yield return Case("char-option-default", "Option<char>[] a=new Option<char>[2]; a[1]=Option<char>.Some('\\uffff'); return a[0].IsNone?a[1].Unwrap():0;", 65535);
        yield return Case("char-option-pattern", "var c=Option<char>.Some('\\uffff'); return c switch { {IsSome:true,Value:<'\\u8000'}=>1, {IsSome:true,Value:char n}=>Echo(n), {IsNone:true}=>0 };", 65535);
        yield return Case("char-result", "var a=Result<char,bool>.Ok('\\ud800'); var b=Result<char,bool>.Err(true); return b.UnwrapErr()?a.Unwrap():0;", 55296);
    }

    private static object[] Case(string name,string body,int expected) => [name,Source(body),expected];
    public static IEnumerable<object[]> Native() => All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static readonly (string Body,string[] Events)[] ResourceTraces=
    [
        ("char[] a=new char[0]; return a.Length;",[]),
        ("char[] a=new char[3]; a[1]='中'; return a[1];",["a1:6","d1"]),
        ("Letters[] a=new Letters[2]; a[1].B='中'; return a[1].B;",["a1:8","d1"]),
        ("Option<char>[] a=new Option<char>[2]; a[1]=Option<char>.Some('中'); return a[1].Unwrap();",["a1:8","d1"]),
        ("List<char> a=new(1); for(int i=0;i<9;i++) a.Add((char)i); char[] b=a.IntoArray(); return b[8];",["a1:2","r1:4","r1:8","r1:16","r1:32","r1:18","d1"])
    ];
}
