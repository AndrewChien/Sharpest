using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalRefTests
{
    [Theory]
    [InlineData("int a=1; int b=7; ref int r=ref(true?ref a:ref b); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref(false?ref a:ref b); a++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int p=ref a; ref int q=ref b; ref int r=ref(true?ref p:ref q); q++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; int c=11; ref int r=ref(true?ref Select(ref a,ref b,false):ref c); b++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=7; ref int r=ref(false?ref a:ref Frozen(in a,in b,true)); return r;", "SHP3006")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node c=(false?ref a:ref FrozenNodes(in b,in b,true)); return c.Value;", "OWN2003")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node c=(true?ref FrozenNodes(in a,in a,true):ref b); return c.Value;", "OWN2003")]
    [InlineData("Node a=Make(1); Node b=Make(7); (false?ref a:ref FrozenNodes(in b,in b,true)).Value=9; return 0;", "SHP3006")]
    [InlineData("Node a=Make(1); Node b=Make(7); (true?ref FrozenNodes(in a,in a,true):ref b).Value=9; return 0;", "SHP3006")]
    [InlineData("Node a=Make(1); return (true?ref a:ref FrozenNodes(Make(7),in a,false)).Value;", "SHP3010")]
    [InlineData("Node a=Make(1); return (false?ref FrozenNodes(in a,Make(7),true):ref a).Value;", "SHP3010")]
    [InlineData("int a=1; byte b=7; ref int r=ref(true?ref a:ref b); return r;", "SHP1004")]
    [InlineData("int a=1; ref int r=ref(true?ref a:ref(1+2)); return r;", "SHP3008")]
    [InlineData("int a=1; int b=7; return true?ref a:b;", "SHP3008")]
    [InlineData("int a=1; int b; ref int r=ref(true?ref a:ref b); return r;", "SHP2001")]
    [InlineData("Node[] a=new[] { Make(1) }; Node b=Make(7); Node c=(false?ref b:ref a[0]); return c.Value;", "SHP3014")]
    [InlineData("Node[] a=new[] { Make(1) }; Node b=Make(7); Node c=(true?ref a[0]:ref b); return c.Value;", "SHP3014")]
    [InlineData("Node[] a=new[] { Make(1) }; Node b=Make(7); Node c=Make(11); Node d=Nodes(ref(true?ref a[0]:ref b),ref c,true); return d.Value;", "SHP3014")]
    [InlineData("Node[] a=new[] { Make(1) }; Node b=Make(7); Node c=Make(11); Node d=Nodes(ref(false?ref b:ref a[0]),ref c,true); return d.Value;", "SHP3014")]
    [InlineData("Node a=Make(1); Node b=Make(7); Node c=(true?ref a:ref b); return b.Value+c.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=Make(7); ref Node r=ref(true?ref a:ref b); Node c=r; r=Make(9); return a.Value+b.Value+c.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); Holder h=new() { Child=Make(7),Tag=3 }; (true?ref a:ref h.Child)=ReplaceHolder(ref h); return 0;", "OWN2002")]
    public void Conditional_candidates_keep_all_permissions_and_state(string body, string code)
    {
        var source = ConditionalRefCases.Source(body).Replace("public static int Main()",
            "static Node ReplaceHolder(ref Holder h) { h=new() { Child=Make(9),Tag=1 }; return Make(11); }\npublic static int Main()");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static ref int Bad(ref int a,bool choose) { int b=7; return ref(choose?ref a:ref b); }")]
    [InlineData("static ref int Bad(ref int a,bool choose) { int b=7; ref int r=ref(choose?ref b:ref a); return ref r; }")]
    [InlineData("static ref int Bad(ref int a,bool choose) { int b=7; return ref(choose?ref a:ref One(ref b)); }")]
    public void A_valid_arm_cannot_hide_local_escape(string declaration)
    {
        var compilation = FrontendTests.Compile(ConditionalRefCases.Source("return 0;")
            .Replace("public static int Main()", declaration + "\npublic static int Main()"));
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3010");
        Assert.False(compilation.Success);
    }

    [Fact]
    public void Conditional_contracts_and_pointer_phi_preserve_both_sources()
    {
        var compilation = FrontendTests.Compile(ConditionalRefCases.Source("int a=1; int b=7; return Choose(ref a,ref b,false);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var name in new[] { "Choose", "RecursiveChoice" })
            Assert.Equal([0, 1], compilation.Hir!.Functions.Single(f => f.Symbol.Name == name).Symbol.BorrowReturnSources.Select(s => s.ParameterIndex));
        var llvm = compilation.EmitLlvm();
        Assert.Contains(" = phi ptr ", llvm);
        Assert.Contains("ret ptr ", llvm);
        Assert.Equal(7, compilation.Interpret());
    }
}
