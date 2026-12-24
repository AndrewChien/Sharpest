using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringTests
{
    [Theory]
    [MemberData(nameof(StringCases.All),MemberType=typeof(StringCases))]
    public void Reference_preserves_utf8_string_semantics(string name,string source,int expected)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
    }

    [WindowsTheory]
    [MemberData(nameof(StringCases.Native),MemberType=typeof(StringCases))]
    public async Task Native_preserves_utf8_string_semantics(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("string a=\"A\"; string b=a; return a.ByteLength;","OWN2001")]
    [InlineData("byte[] a={65}; var s=string.FromUtf8(a); return a.Length;","OWN2001")]
    [InlineData("byte[] a={65}; ReadOnlySpan<byte> b=a; var s=string.FromUtf8(a); return b[0];","OWN2002")]
    [InlineData("string s=Dynamic(); var b=s.AsBytes(); s=\"B\"; return b[0];","OWN2002")]
    [InlineData("string s=Dynamic(); var b=s.AsBytes(); string t=s; return b[0];","OWN2002")]
    [InlineData("string s=\"A\"; var b=s.AsBytes(); b[0]=66; return 0;","SHP3006")]
    [InlineData("string s=\"A\"; Span<byte> b=s.AsBytes(); return b[0];","SHP1004")]
    [InlineData("return \"A中😀\".Length;","SHP3024")]
    [InlineData("return \"A\"[0];","SHP3024")]
    [InlineData("foreach(var c in \"A\") { } return 0;","SHP3024")]
    [InlineData("string s=\"\\uD800\"; return 0;","SHP3024")]
    [InlineData("string s=\"\\uDC00\"; return 0;","SHP3024")]
    [InlineData("var s=string.FromUtf8(new int[1]); return 0;","SHP1004")]
    [InlineData("var s=string.FromUtf8(); return 0;","SHP3024")]
    [InlineData("var s=string.FromUtf8<int>(new byte[0]); return 0;","SHP3024")]
    [InlineData("string s=\"A\"; return s.AsBytes<int>().Length;","SHP3024")]
    [InlineData("string s=\"A\"; string t=Echo(s); return Read(s);","OWN2001")]
    public void Invalid_ownership_encoding_and_migration_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(StringCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static ReadOnlySpan<byte> Bad() { string s=\"A\"; return s.AsBytes(); }")]
    [InlineData("static ReadOnlySpan<byte> Bad(string s) => s.AsBytes();")]
    public void Owned_string_views_cannot_escape(string helper)
    {
        var compilation=FrontendTests.Compile(StringCases.Source("return 0;",helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3010");
    }

    [Fact]
    public void User_declarations_cannot_replace_the_embedded_validator()
    {
        var compilation=FrontendTests.Compile(StringCases.Source("return string.FromUtf8(new byte[] {255}).IsOk ? 1 : 0;")+
            "namespace Sharpest.CompilerRuntime.Text { public static class Utf8 { public static bool TryCountRunes(ReadOnlySpan<byte> b,out int count,out int error) { count=1; error=-1; return true; } } }");
        Assert.False(compilation.Success);
    }

    [Fact]
    public void String_layout_is_fixed_and_literals_are_deduplicated()
    {
        var compilation=FrontendTests.Compile(StringCases.Source("string a=\"A中😀\",b=\"A中😀\"; return a==b ? 0 : 1;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(16,TargetLayout.Get(TypeSymbol.String).Size);
        Assert.Equal(8,TargetLayout.Get(TypeSymbol.String).Alignment);
        Assert.False(TypeSymbol.String.IsCopy);
        Assert.True(TypeSymbol.String.HasDefaultValue);
        Assert.Null(TargetLayout.Get(TypeSymbol.String).Niche);
        var ir=compilation.EmitLlvm();
        Assert.Single(ir.Split('\n'),l=>l.Contains("private unnamed_addr constant"));
        Assert.Contains("\\41\\E4\\B8\\AD\\F0\\9F\\98\\80",ir);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incorrect_string_layout_is_rejected(bool optimize)
    {
        var compilation=FrontendTests.Compile(StringCases.Source("return Read(\"A\");"));
        var ir=compilation.EmitLlvm().Replace("%sharpest.string = type { ptr, i32, i32 }","%sharpest.string = type { ptr, i32, i64 }");
        using var directory=new TestDirectory();
        Assert.Throws<InvalidOperationException>(()=>NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"bad.obj"),optimize,compilation.Lir!.LayoutTypes));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_native_strings_match_independent_unicode_oracle(bool optimize)
    {
        var source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","StringKernels.sp"));
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("strings.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"strings.dll"),
            [new("construct4","Sharpest.StringBench.Kernels.Construct4"),new("scan","Sharpest.StringBench.Kernels.Scan"),
             new("equal","Sharpest.StringBench.Kernels.Equal"),new("literal","Sharpest.StringBench.Kernels.Literal")],optimize);
        var report=StringProbe.Run(build.LibraryPath,optimize ? "SharpestO2" : "SharpestO0");
        Assert.Equal(1554337,report.Checks);
        Assert.Equal(185,report.Outputs.Count);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Borrow_only_string_code_needs_no_heap_runtime(bool optimize)
    {
        var compilation=FrontendTests.Compile("static class Program { static int Read(in string s)=>s.RuneCount; static int Main()=>0; }");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.DoesNotContain("@HeapAlloc",compilation.EmitLlvm());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"borrow.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Missing_string_layout_is_rejected(bool optimize)
    {
        var compilation=FrontendTests.Compile(StringCases.Source("return 0;"));
        var ir=compilation.EmitLlvm().Replace("%sharpest.string","%wrong.string");
        using var directory=new TestDirectory();
        Assert.Throws<InvalidOperationException>(()=>NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"bad.obj"),optimize,compilation.Lir!.LayoutTypes));
    }
}
