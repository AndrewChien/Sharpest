using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringLiteralConcatTests
{
    public static IEnumerable<object[]> Literals()
    {
        yield return ["ascii", "\"ab\"+\"cd\"", "abcd"];
        yield return ["empty-left", "\"\"+\"中\"", "中"];
        yield return ["empty-right", "\"😀\"+\"\"", "😀"];
        yield return ["empty-both", "\"\"+\"\"", ""];
        yield return ["nul", "\"A\\0\"+\"中\\0\"", "A\0中\0"];
        yield return ["unicode", "\"\\u007f\\u0080\"+\"\\u07ff\\u0800\\U0010ffff\"", "\u007f\u0080\u07ff\u0800\U0010ffff"];
        yield return ["combining", "\"e\"+\"\\u0301\"", "e\u0301"];
        yield return ["verbatim", "@\"A\\B\"+@\"中\"\"C\"", "A\\B中\"C"];
        yield return ["raw", "\"\"\"A\\B\"\"\"+\"中\"", "A\\B中"];
        yield return ["left-nested", "\"A\"+\"中\"+\"😀\"+\"\\0\"", "A中😀\0"];
        yield return ["right-nested", "\"A\"+(\"中\"+(\"😀\"+\"\\0\"))", "A中😀\0"];
        yield return ["literal-interpolation", "$\"A{\"中\"}\"+\"😀\"", "A中😀"];
        yield return ["long-chain", string.Join("+",Enumerable.Repeat("\"中\"",120)), string.Concat(Enumerable.Repeat("中",120))];
    }

    [Theory]
    [MemberData(nameof(Literals))]
    public void Literal_values_match_csharp(string name,string expression,string value)
    {
        _=name;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Source(expression,value)));
    }

    [Theory]
    [MemberData(nameof(Literals))]
    public void Literal_concatenation_needs_no_owned_buffer(string name,string expression,string value)
    {
        _=name;
        var compilation=FrontendTests.Compile(Source(expression,value));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(0,result.AllocationCount);
        Assert.Equal(0,result.DropCount);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadByte(int kind,int index);

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Native_literals_preserve_every_utf8_byte(bool optimize)
    {
        var cases=Literals().ToArray();
        var branches=string.Join("\n",cases.Select((c,i)=>$"if(kind=={i})return {c[1]};"));
        var source="using System; static class LiteralKernels { static string Text(int kind){"+branches+"return \"\";} "+
            "public static int Read(int kind,int index){string text=Text(kind);var bytes=text.AsBytes();"+
            "if(index<0)return bytes.Length;return index<bytes.Length?bytes[index]:-1;} }";
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("literal-concat.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"literals.dll"),[new("read_byte","LiteralKernels.Read")],optimize);
        var library=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var read=Marshal.GetDelegateForFunctionPointer<ReadByte>(NativeLibrary.GetExport(library,"read_byte"));
            for(int kind=-1;kind<=cases.Length;kind++)
            {
                var expected=kind<0||kind==cases.Length?[]:Encoding.UTF8.GetBytes((string)cases[kind][2]);
                Assert.Equal(expected.Length,read(kind,-1));
                for(int index=0;index<expected.Length;index++)Assert.Equal(expected[index],read(kind,index));
                Assert.Equal(-1,read(kind,expected.Length));
            }
        }
        finally { NativeLibrary.Free(library); }
    }

    [Theory]
    [InlineData("\"\\ud800\"+\"B\"")]
    [InlineData("\"A\"+\"\\udc00\"")]
    [InlineData("\"\\ud83d\"+\"\\ude00\"")]
    [InlineData("(\"A\"+\"B\")+\"\\ud800\"")]
    public void Every_operand_must_be_valid_utf8_before_folding(string expression)
    {
        var compilation=FrontendTests.Compile(Source(expression,""));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3024");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("string a=\"A\"+\"B\";string b=a;return a.ByteLength;","OWN2001")]
    [InlineData("string a=\"A\"+\"B\";var bytes=a.AsBytes();a+=\"C\";return bytes[0];","OWN2002")]
    public void Folding_preserves_move_and_borrow_rules(string body,string code)
    {
        var compilation=FrontendTests.Compile("using System;static class Program{static int Main(){"+body+"}}");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (StringConcatCases.Source("string a=\"A\"+\"B\";a+=\"中\";return Read(a);"),["a1:8","d1"]);
        yield return (StringConcatCases.Source("TextPair p=new(){Left=\"A\"+\"B\",Right=\"中\"+\"😀\"};return Read(p.Left);"),[]);
        yield return (StringConcatCases.Source("string a=Dynamic();a=\"A\"+\"B\";return Read(a);"),["a1:8","d1"]);
        yield return (StringConcatCases.Source("return Read(\"A\"+\"B\"+Dynamic());"),["a1:8","a2:10","d2","d1"]);
    }

    private static string Source(string expression,string value)=>
        "static class Program{static int Main(){string text="+expression+";return text=="+SymbolDisplay.FormatLiteral(value,true)+"?0:1;}}";
}
