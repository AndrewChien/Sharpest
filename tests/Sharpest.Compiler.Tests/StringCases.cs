namespace Sharpest.Compiler.Tests;

public static class StringCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        struct TextPair { public string Left; public string Right; }
        class TextBox { public string Value; }
        static class Program
        {
            static string Dynamic() => string.FromUtf8(new byte[] {65,228,184,173,240,159,152,128}).Unwrap();
            static int Read(in string text) => text.ByteLength+text.RuneCount;
            static string Echo(string text) => text;
            static string Replace(ref string text) { string old=text; text=Dynamic(); return old; }
            static void Make(out string text) { text=Dynamic(); }
            static ReadOnlySpan<byte> Bytes(in string text) => text.AsBytes();
        """ + helpers + "\n public static int Main() { " + body + " }\n}";

    public static IEnumerable<object[]> All()
    {
        yield return Case("literal", "string s=\"A中😀\"; return Read(s);", 11);
        yield return Case("empty", "string a=default; string b=\"\"; return a==b && a.RuneCount==0 ? 7 : 0;", 7);
        yield return Case("verbatim", "string s=@\"A\"\"B\"; return s.ByteLength+s.RuneCount;", 6);
        yield return Case("raw", "string s=\"\"\"A中😀\"\"\"; return Read(s);", 11);
        yield return Case("escapes", "string s=\"\\0\\n\\t\\\\\\\"\"; return Read(s);", 10);
        yield return Case("surrogate_pair", "string s=\"\\uD83D\\uDE00\"; return Read(s);", 5);
        yield return Case("content_equal", "string s=Dynamic(); return s==\"A中😀\" && s==s && !(s!=s) ? Read(s) : 0;", 11);
        yield return Case("not_normalized", "string a=\"é\",b=\"e\\u0301\"; return a!=b && a.RuneCount==1 && b.RuneCount==2 ? 7 : 0;", 7);
        yield return Case("unequal", "return \"AB\"!=\"AC\" && \"AB\"!=\"ABC\" && \"\"!=\"A\" ? 7 : 0;", 7);
        string blockText=string.Concat(Enumerable.Repeat("A\0中😀",5));
        string blockLiteral=Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(blockText,true);
        string blockBytes=string.Join(",",System.Text.Encoding.UTF8.GetBytes(blockText));
        string blockConstruct="string a=string.FromUtf8(new byte[] {"+blockBytes+"}).Unwrap(); ";
        yield return Case("block_unicode_equal",blockConstruct+"return a=="+blockLiteral+" ? 7 : 0;",7);
        yield return Case("block_unicode_different",blockConstruct+"return a!="+
            Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(blockText.Replace("中","文"),true)+" ? 7 : 0;",7);
        yield return Case("block_unicode_length",blockConstruct+"return a!="+
            Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(blockText+"A",true)+" ? 7 : 0;",7);
        yield return Case("dynamic", "byte[] b={65,228,184,173,240,159,152,128}; var r=string.FromUtf8(b); string s=r.Unwrap(); return Read(s);", 11);
        yield return Case("dynamic_empty", "string s=string.FromUtf8(new byte[0]).Unwrap(); return s==default(string) ? 7 : 0;", 7);
        yield return Case("error", "byte[] b={65,255}; var r=string.FromUtf8(b); return r.IsErr ? r.UnwrapErr() : 99;", 1);
        yield return Case("truncated", "return string.FromUtf8(new byte[] {65,228,184}).UnwrapErr();", 1);
        yield return Case("move", "string a=Dynamic(); string b=a; return Read(b);", 11);
        yield return Case("self_move", "string a=Dynamic(); a=a; return Read(a);", 11);
        yield return Case("replace", "string a=Dynamic(); string old=Replace(ref a); return Read(old)+Read(a);", 22);
        yield return Case("out", "string a; Make(out a); return Read(a);", 11);
        yield return Case("return", "return Read(Echo(Dynamic()));", 11);
        yield return Case("views", "string s=Dynamic(); var a=s.AsBytes(); var b=Bytes(s).Slice(1,3); return a[0]+b[0];", 293);
        yield return Case("view_last_use", "string s=Dynamic(); var b=s.AsBytes(); int n=b[0]; s=\"B\"; return n+s.ByteLength;", 66);
        yield return Case("temporary_view", "return Dynamic().AsBytes()[0];", 65);
        yield return Case("borrowed_iteration", "string s=\"AB\"; int n=0; foreach(byte b in s.AsBytes()) n+=b; return n;", 131);
        yield return Case("fields", "TextPair p=new() { Left=Dynamic(),Right=\"B\" }; string a=p.Left; p.Left=\"C\"; return Read(a)+Read(p.Left)+Read(p.Right);", 15);
        yield return Case("class", "TextBox p=new() { Value=Dynamic() }; return Read(p.Value);", 11);
        yield return Case("default_fields", "TextPair p=default; TextBox b=new(); return p.Left.ByteLength+p.Right.RuneCount+b.Value.ByteLength;", 0);
        yield return Case("arrays", "string[] a={Dynamic(),\"B\"}; a[1]=Dynamic(); return Read(a[0])+Read(a[1]);", 22);
        yield return Case("array_default", "string[] a=new string[2]; return a[0]==a[1] ? 7 : 0;", 7);
        yield return Case("list", "List<string> a=new(1); a.Add(Dynamic()); a.Add(\"B\"); int n=0; foreach(string s in a.IntoIter()) n+=Read(s); return n;", 13);
        yield return Case("iteration_break", "string[] a={Dynamic(),Dynamic()}; foreach(string s in a.IntoIter()) return Read(s); return 0;", 11);
        yield return Case("option", "var a=Option<string>.Some(Dynamic()); return Read(a.Unwrap());", 11);
        yield return Case("result_error_string", "var a=Result<int,string>.Err(Dynamic()); return Read(a.UnwrapErr());", 11);
        yield return Case("pattern", "var a=string.FromUtf8(new byte[] {65}); return a switch { {IsOk:true,Value:var s}=>Read(s), {IsErr:true,Error:var e}=>e };", 2);
        yield return Case("conditional", "bool flag=true; string a=flag ? Dynamic() : \"B\"; return Read(a);", 11);
        yield return Case("loop", "int n=0; for(int i=0;i<4;i++) { string s=Dynamic(); n+=Read(s); } return n;", 44);
    }

    private static object[] Case(string name,string body,int expected) => [name,Source(body),expected];

    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] {false,true}.Select(o => c.Append((object)o).ToArray()));

    public static readonly (string Body,string[] Events)[] ResourceTraces =
    [
        ("string s=\"A中😀\"; return Read(s);", []),
        ("string s=default; return Read(s);", []),
        ("string s=Dynamic(); return Read(s);", ["a1:8","d1"]),
        ("var r=string.FromUtf8(new byte[] {65,255}); return r.UnwrapErr();", ["a1:2","d1"]),
        ("var r=string.FromUtf8(new byte[0]); return r.IsOk ? 7 : 0;", []),
        ("string s=Dynamic(); string t=s; return Read(t);", ["a1:8","d1"]),
        ("string s=Dynamic(); s=\"B\"; return Read(s);", ["a1:8","d1"]),
        ("string s=Dynamic(); s=Dynamic(); return Read(s);", ["a1:8","a2:8","d1","d2"]),
        ("TextPair p=new() { Left=Dynamic(),Right=Dynamic() }; return Read(p.Left);", ["a1:8","a2:8","d1","d2"]),
        ("TextBox p=new() { Value=Dynamic() }; return Read(p.Value);", ["a1:16","a2:8","d2","d1"]),
        ("string[] a={Dynamic(),\"B\"}; return Read(a[0]);", ["a1:32","a2:8","d2","d1"]),
        ("List<string> a=new(1); a.Add(Dynamic()); a.Add(\"B\"); return a.Count;", ["a1:16","a2:8","r1:32","d2","d1"]),
        ("string[] a={Dynamic(),Dynamic()}; foreach(string s in a.IntoIter()) return Read(s); return 0;", ["a1:32","a2:8","a3:8","d2","d3","d1"]),
        ("var a=Option<string>.Some(Dynamic()); return a.IsSome ? 7 : 0;", ["a1:8","d1"]),
        ("return Read(Echo(Dynamic()));", ["a1:8","d1"]),
        ("string s=\"B\"; Make(out s); return Read(s);", ["a1:8","d1"])
    ];
}
