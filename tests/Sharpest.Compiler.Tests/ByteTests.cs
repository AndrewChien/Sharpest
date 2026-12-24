using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ByteTests
{
    [Theory]
    [MemberData(nameof(ByteCases.All), MemberType = typeof(ByteCases))]
    public void Byte_values_match_independent_csharp(string name, string source, int expected)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter,
            Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13));
    }

    [Theory]
    [MemberData(nameof(ByteCases.All), MemberType = typeof(ByteCases))]
    public void Reference_preserves_byte_semantics(string name, string source, int expected)
    {
        _ = name;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(expected, compilation.Interpret());
    }

    [WindowsTheory]
    [MemberData(nameof(ByteCases.Native), MemberType = typeof(ByteCases))]
    public async Task Native_preserves_byte_semantics(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("byte b=256; return 0;", "SHP1004")]
    [InlineData("byte b=-1; return 0;", "SHP1004")]
    [InlineData("int n=1; byte b=n; return 0;", "SHP1004")]
    [InlineData("byte b=(byte)256; return 0;", "SHP1004")]
    [InlineData("byte b=(byte)-1; return 0;", "SHP1004")]
    [InlineData("byte b=1; b+=256; return 0;", "SHP1004")]
    [InlineData("byte b=1; int n=2; b+=n; return 0;", "SHP1004")]
    [InlineData("byte b=255; b/=-2; return 0;", "SHP1004")]
    [InlineData("byte b=(byte)true; return 0;", "SHP1004")]
    [InlineData("byte b=1; return (bool)b ? 1 : 0;", "SHP1004")]
    [InlineData("byte b=1; ref int n=ref b; return n;", "SHP1004")]
    [InlineData("byte b=1; return Read(in b);", "SHP1004")]
    [InlineData("int n=1; return Replace(ref n,2);", "SHP1004")]
    [InlineData("int n; Set(out n,2); return n;", "SHP1004")]
    [InlineData("byte b=1; return ReadByte(in (byte)b);", "SHP3004")]
    [InlineData("byte b; return b;", "SHP2001")]
    [InlineData("byte[] b={1}; ReadOnlySpan<byte> s=b; s[0]++; return 0;", "SHP3006")]
    [InlineData("byte[] b={1}; ref byte n=ref b[0]; b=new byte[2]; return n;", "OWN2002")]
    [InlineData("byte b=255; return b switch { <128=>1, >=128=>2, _=>3 };", "SHP3022")]
    [InlineData("byte b=255; return b switch { <255=>1 };", "SHP3021")]
    [InlineData("byte b=1; return b switch { 256=>1, _=>0 };", "SHP3020")]
    [InlineData("byte b=1; return b switch { < -1=>1, _=>0 };", "SHP3020")]
    [InlineData("byte b=1; return b switch { int n=>n };", "SHP3020")]
    [InlineData("var b=Option<byte>.Some(1); return b switch { {IsSome:true,Value:<255}=>1, {IsNone:true}=>0 };", "SHP3021")]
    [InlineData("byte b=1; checked { b++; } return b;", "SHP0002")]
    [InlineData("bool flag=true; byte b=flag ? 128 : 255; return b;", "SHP1004")]
    [InlineData("byte b=128; bool flag=true; var n=flag ? b : 1; return Echo(n);", "SHP1004")]
    public void Invalid_conversions_and_byte_access_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(ByteCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Byte_layout_has_no_invalid_representations()
    {
        var compilation = FrontendTests.Compile(ByteCases.Source("var a=Option<byte>.Some(255); return a.Unwrap();"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(1, TargetLayout.Get(TypeSymbol.Byte).Size);
        Assert.Equal(1, TargetLayout.Get(TypeSymbol.Byte).Alignment);
        Assert.Null(TargetLayout.Get(TypeSymbol.Byte).Niche);
        var bytes = compilation.Hir!.Types.Single(t => t.Name == "Bytes");
        var mixed = compilation.Hir.Types.Single(t => t.Name == "Mixed");
        Assert.Equal(3, TargetLayout.Get(bytes).Size);
        Assert.Equal(new[] {0, 1, 2}, TargetLayout.Get(bytes).Fields.Select(f => f.Offset));
        Assert.Equal(12, TargetLayout.Get(mixed).Size);
        Assert.Equal(new[] {0, 4, 8}, TargetLayout.Get(mixed).Fields.Select(f => f.Offset));
        var option = compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().Single();
        Assert.Equal(2, TargetLayout.Get(option).Size);
        Assert.Null(TargetLayout.GetVariant(option).Niche);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Wrong_byte_field_layout_is_rejected(bool optimize)
    {
        var compilation = FrontendTests.Compile(ByteCases.Source("return 0;"));
        var ir = compilation.EmitLlvm().Replace("%t0 = type { i8, i8, i8 }", "%t0 = type { i32, i8, i8 }");
        Assert.NotEqual(compilation.EmitLlvm(), ir);
        using var directory = new TestDirectory();
        Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(ir,
            Path.Combine(directory.Path,"bad.obj"), optimize, compilation.Lir!.LayoutTypes));
    }

    [WindowsTheory]
    [InlineData("byte b=255; byte z=0; b/=z; return b;", false)]
    [InlineData("byte b=255; byte z=0; b/=z; return b;", true)]
    [InlineData("byte[] b={255}; byte i=1; return b[i];", false)]
    [InlineData("byte[] b={255}; byte i=1; return b[i];", true)]
    public async Task Invalid_byte_operations_panic(string body, bool optimize)
    {
        var compilation = FrontendTests.Compile(ByteCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
