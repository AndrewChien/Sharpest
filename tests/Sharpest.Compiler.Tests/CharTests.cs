using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CharTests
{
    [Theory]
    [MemberData(nameof(CharCases.All),MemberType=typeof(CharCases))]
    public void Scalar_values_match_actual_CSharp(string name,string source,int expected)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,VariantPatternCases.Adapter,
            Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13));
    }

    [Theory]
    [MemberData(nameof(CharCases.All),MemberType=typeof(CharCases))]
    public void Hir_preserves_UTF16_code_units(string name,string source,int expected)
    {
        _=name;var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
    }

    [WindowsTheory]
    [MemberData(nameof(CharCases.Native),MemberType=typeof(CharCases))]
    public async Task Native_preserves_UTF16_code_units(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var result=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(result.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("char c=65;")]
    [InlineData("byte b=65; char c=b;")]
    [InlineData("char c='A'; byte b=c;")]
    [InlineData("char c=(char)65536;")]
    [InlineData("char c=(char)-1;")]
    [InlineData("byte b=(byte)'\\uffff';")]
    [InlineData("char c='A'; c+=1;")]
    [InlineData("char c='A'; byte b=1; c+=b;")]
    [InlineData("char c='A'; int n=1; c+=n;")]
    [InlineData("bool f=true; var a=f?(byte)1:'A';")]
    [InlineData("var a=new[]{(byte)1,'A'};")]
    [InlineData("char c='A'; int n=c switch{65=>1,_=>0};")]
    [InlineData("byte b=65; int n=b switch{'A'=>1,_=>0};")]
    [InlineData("char c='A'; ref int n=ref c;")]
    [InlineData("char[] a={'A'}; ReadOnlySpan<char> s=a; s[0]++;")]
    [InlineData("char[] a={'A'}; ref char c=ref a[0]; a=new char[2]; return c;")]
    public void Invalid_numeric_conversions_or_borrows_are_rejected(string body)
    {
        var compilation=FrontendTests.Compile(CharCases.Source(body+" return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Layout_is_two_bytes_with_all_bit_patterns_valid()
    {
        var compilation=FrontendTests.Compile(CharCases.Source("var a=Option<char>.Some('中'); return a.Unwrap();"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(2,TargetLayout.Get(TypeSymbol.Char).Size);
        Assert.Equal(2,TargetLayout.Get(TypeSymbol.Char).Alignment);
        Assert.Null(TargetLayout.Get(TypeSymbol.Char).Niche);
        var mixed=compilation.Hir!.Types.Single(t=>t.Name=="Mixed");
        Assert.Equal(new[]{0,4,8},TargetLayout.Get(mixed).Fields.Select(f=>f.Offset));
        Assert.Equal(12,TargetLayout.Get(mixed).Size);
        Assert.Equal(4,TargetLayout.Get(compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().Single()).Size);
    }
}
