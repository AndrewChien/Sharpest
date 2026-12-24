namespace Sharpest.Compiler.Tests;

public static class ByteCases
{
    public static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        struct Bytes { public byte A; public byte B; public byte C; }
        struct Mixed { public byte A; public int Number; public byte B; }
        class Packet { public byte Tag; public byte[] Data; }
        static class Program
        {
            static byte Narrow(int value) => (byte)value;
            static byte Echo(byte value) => value;
            static int Wide(int value) => value;
            static int Read(in int value) => value;
            static byte ReadByte(in byte value) => value;
            static void Set(out byte value, int input) { value=(byte)input; }
            static ref byte Identity(ref byte value) => ref value;
            static byte Replace(ref byte value, byte next) { byte old=value; value=next; return old; }
            static int Next(ref int index) => index++;
            static byte ReturnByte() => 255;
            public static int Main()
        """ + " { " + body + " }\n}";

    public static IEnumerable<object[]> All()
    {
        yield return Case("byte-boundaries", "byte a=0,b=127,c=128,d=255; return a+b+c+d;", 510);
        yield return Case("byte-constants", "byte a=byte.MaxValue,b=byte.MinValue,c=17*3; return a+b+c;", 306);
        yield return Case("byte-zero-default", "byte a=default; byte b=default(byte); byte c=(byte)default; return a+b+c;", 0);
        yield return Case("byte-runtime-casts", "return Narrow(-1)+Narrow(256)+Narrow(-2147483648)+Narrow(2147483647);", 510);
        yield return Case("byte-unchecked-casts", "byte a=unchecked((byte)-1); unchecked { byte b=(byte)256; return a+b; }", 255);
        yield return Case("byte-constant-narrowing", "byte a=unchecked((byte)(2147483647+1)); byte b=true ? 1 : 256; return a+b;", 1);
        yield return Case("byte-arithmetic-promotions", "byte a=255,b=128; return a+b+a*b+(a-b)+(a/b)+(a%b);", 33278);
        yield return Case("byte-unary-promotions", "byte a=128; return +a + -a + ~a;", -129);
        yield return Case("byte-signed-wide-division", "byte a=255; return a/-2;", -127);
        yield return Case("byte-bitwise", "byte a=128,b=255; return (a&b)+(a|b)+(a^b);", 510);
        yield return Case("byte-shifts", "byte a=255,b=33; return (a<<b)+(a>>b)+(a>>-1);", 637);
        yield return Case("byte-relations", "byte a=128,b=255; return a<b && b>127 && a!=b && b==255 && a<=128 && b>=a ? 7 : 0;", 7);
        yield return Case("byte-assignment-and-call", "byte a; a=Echo(128); byte b=(a=255); return Wide(a)+b+ReturnByte();", 765);
        yield return Case("byte-in-temporary", "byte a=255; return Read(a)+ReadByte(128);", 383);
        yield return Case("byte-ref-out", "byte a; Set(out a,-1); ref byte b=ref Identity(ref a); byte old=Replace(ref b,128); return old+a;", 383);
        yield return Case("byte-prefix-postfix", "byte a=255; byte old=a++; byte next=--a; return old+next+a;", 765);
        yield return Case("byte-increment-type", "byte a=0; var b=--a; return Echo(b);", 255);
        yield return Case("byte-compound-wrap", "byte a=250; byte b=(a+=10); a-=20; a*=3; return a+b;", 212);
        yield return Case("byte-compound-signedness", "byte a=255; a/=128; a|=128; a%=128; return a;", 1);
        yield return Case("byte-compound-shifts", "byte a=255; int shift=33; a<<=shift; a>>=shift; return a;", 127);
        yield return Case("byte-compound-old-value", "byte a=250; a+=(a=2); return a;", 252);
        yield return Case("byte-index-once", "byte[] a={250}; int i=0; byte r=(a[Next(ref i)]+=10); return a[0]+10*i+r;", 18);
        yield return Case("byte-index-increment-once", "byte[] a={255}; int i=0; byte r=a[Next(ref i)]++; return a[0]+i+r;", 256);
        yield return Case("byte-conditional-constant-right", "byte a=128; bool flag=true; var b=flag ? a : 1; return Wide(b);", 128);
        yield return Case("byte-conditional-constant-left", "byte a=128; bool flag=false; var b=flag ? 1 : a; return Wide(b);", 128);
        yield return Case("byte-conditional-int", "byte a=255; bool flag=false; var b=flag ? a : 300; return b;", 300);
        yield return Case("byte-conditional-target", "bool flag=true; byte a=flag ? (byte)128 : (byte)255; return a;", 128);
        yield return Case("byte-array-default", "byte n=3; byte[] a=new byte[n]; a[1]=255; byte index=1; return a[index]+a[0]+a.Length;", 258);
        yield return Case("byte-array-implicit", "byte a=128; byte[] b=new[] { a,(byte)255 }; return b[0]+b[1];", 383);
        yield return Case("byte-array-common-int", "byte a=255; int[] b=new[] { a,256 }; return b[0]+b[1];", 511);
        yield return Case("byte-span-slice", "byte[] a={0,128,255}; Span<byte> s=a; byte start=1,length=2; var t=s.Slice(start,length); t[0]++; return t[0]+t[1];", 384);
        yield return Case("byte-readonly-span", "byte[] a={128,255}; ReadOnlySpan<byte> s=a; int sum=0; foreach(byte b in s) sum+=b; return sum;", 383);
        yield return Case("byte-ref-foreach", "byte[] a={128,255}; Span<byte> s=a; foreach(ref byte b in s) b++; return a[0]+a[1];", 129);
        yield return Case("byte-list-growth", "byte n=1; List<byte> a=new(n); for(int i=0;i<9;i++) a.Add((byte)(i+128)); return a[8]+a.Count;", 145);
        yield return Case("byte-list-shrink", "List<byte> a=new(8); a.Add(128); a.Add(255); byte[] b=a.IntoArray(); return b[0]+b[1];", 383);
        yield return Case("byte-consuming-iteration", "byte[] a={128,255}; int n=0; foreach(byte b in a.IntoIter()) n+=b; return n;", 383);
        yield return Case("byte-fields", "Mixed a=new() { A=128,Number=7,B=255 }; Mixed b=a; b.A++; return a.A+b.A+b.B+b.Number;", 519);
        yield return Case("byte-packet", "Packet a=new() { Tag=255,Data=new byte[] {128,255} }; a.Data[0]++; return a.Tag+a.Data[0]+a.Data[1];", 639);
        yield return Case("byte-switch", "byte b=255; return b switch { <128=>1, 128=>2, >=129 and <=254=>3, 255=>7 };", 7);
        yield return Case("byte-switch-capture", "byte b=128; return b switch { 0=>0, byte x when x>127=>Echo(x), _=>1 };", 128);
        yield return Case("byte-switch-cast-constant", "byte b=255; return b switch { unchecked((byte)-1)=>7, _=>0 };", 7);
        yield return Case("byte-switch-int-input", "int n=255; return n switch { (byte)255=>7, _=>0 };", 7);
        yield return Case("byte-option-all-values", "int sum=0; for(int i=0;i<256;i++) { var b=Option<byte>.Some((byte)i); sum+=b.Unwrap(); } return sum;", 32640);
        yield return Case("byte-option-default-array", "Option<byte>[] a=new Option<byte>[2]; a[1]=Option<byte>.Some(255); return a[0].IsNone ? a[1].Unwrap() : 0;", 255);
        yield return Case("byte-option-pattern", "var b=Option<byte>.Some(255); return b switch { {IsSome:true,Value:<128}=>1, {IsSome:true,Value:byte n}=>Echo(n), {IsNone:true}=>0 };", 255);
        yield return Case("byte-result-overlay", "var b=Result<byte,bool>.Err(true); var c=Result<byte,bool>.Ok(255); return b.UnwrapErr() ? c.Unwrap() : 0;", 255);
        yield return Case("byte-nested-option", "var b=Option<Option<byte>>.Some(Option<byte>.Some(255)); var c=Option<Option<byte>>.Some(Option<byte>.None); return c.Unwrap().IsNone ? b.Unwrap().Unwrap() : 0;", 255);
    }

    private static object[] Case(string name, string body, int expected) => [name, Source(body), expected];
    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] { c.Append(false).ToArray(), c.Append(true).ToArray() });

    public static readonly (string Body, string[] Events)[] ResourceTraces =
    [
        ("byte[] a=new byte[0]; return a.Length;", []),
        ("byte[] a=new byte[3]; a[1]=255; return a[1];", ["a1:3", "d1"]),
        ("byte[] a={0,128,255}; Span<byte> s=a; var t=s.Slice(1,2); t[0]++; return t[0];", ["a1:3", "d1"]),
        ("List<byte> a=new(1); for(int i=0;i<9;i++) a.Add((byte)(i+128)); byte[] b=a.IntoArray(); return b[8];",
            ["a1:1", "r1:2", "r1:4", "r1:8", "r1:16", "r1:9", "d1"]),
        ("Option<byte>[] a=new Option<byte>[3]; a[1]=Option<byte>.Some(255); return a[1].Unwrap();", ["a1:6", "d1"]),
        ("Result<byte,bool>[] a={Result<byte,bool>.Ok(255),Result<byte,bool>.Err(true)}; return a[0].Unwrap();", ["a1:4", "d1"]),
        ("Packet a=new() { Tag=255,Data=new byte[] {0,128,255} }; return a.Data[2];", ["a1:24", "a2:3", "d2", "d1"]),
        ("Bytes[] a=new Bytes[2]; a[1].C=255; return a[1].C;", ["a1:6", "d1"]),
        ("Option<Bytes>[] a=new Option<Bytes>[2]; a[1]=Option<Bytes>.Some(new() { C=255 }); return a[1].Unwrap().C;", ["a1:8", "d1"]),
        ("List<Option<byte>> a=new(1); a.Add(Option<byte>.Some(255)); a.Add(Option<byte>.None); return a[0].Unwrap();", ["a1:2", "r1:4", "d1"])
    ];
}
