using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayTests
{
    [Theory]
    [InlineData("int[] a=Make(1); int[] b=a; return a[0];", "OWN2001")]
    [InlineData("int[] a=Make(1); Consume(a); return a.Length;", "OWN2001")]
    [InlineData("int[] a; a[0]=1; return 0;", "SHP2001")]
    [InlineData("int[] a=default; return 0;", "SHP3005")]
    [InlineData("int[] a=Make(1); a.Length=2; return 0;", "SHP3004")]
    [InlineData("int[] a=Make(1); ref int r=ref a[0]; a=Make(7); return r;", "OWN2002")]
    [InlineData("int[] a=Make(1); ref int r=ref a[0]; int[] b=a; return r;", "OWN2002")]
    [InlineData("int[] a=Make(1); ref int r=ref a[0]; a[1]=7; return r;", "OWN2002")]
    [InlineData("int[] a=Make(1); ref int r=ref a[0]; ref int s=ref a[1]; return r+s;", "OWN2002")]
    [InlineData("int[] a=Make(1); ref readonly int r=ref a[0]; a[1]=7; return r;", "OWN2002")]
    [InlineData("int[] a=Make(1); ref readonly int[] r=ref a; r[0]=7; return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ref readonly int[] r=ref a; r[0]++; return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ref readonly int[] r=ref a; Set(ref r[0],7); return 0;", "SHP3006")]
    [InlineData("int[] a=Make(1); ref readonly int[] r=ref a; int[] b=r; return b.Length;", "OWN2003")]
    [InlineData("int[] a=Make(1); a[ReplaceIndex(ref a)]=7; return 0;", "OWN2002")]
    [InlineData("int[] a=Make(1); a[0]=Consume(a); return 0;", "OWN2002")]
    [InlineData("int[] a=Make(1); a[0]=(a=Make(7))[0]; return 0;", "OWN2002")]
    [InlineData("ref int r=ref Make(1)[0]; return r;", "SHP3008")]
    [InlineData("int[] a=new int[true]; return 0;", "SHP1004")]
    [InlineData("int[] a=Make(1); return a[true];", "SHP1004")]
    [InlineData("int[] a=new int[] { true }; return 0;", "SHP1004")]
    [InlineData("var a=new[] { 1,true }; return 0;", "SHP1004")]
    [InlineData("int[] a=new int[2] { 1 }; return 0;", "SHP3012")]
    [InlineData("Holder[] a=new Holder[2]; return 0;", "SHP3012")]
    [InlineData("Owner[] a=new Owner[2]; return 0;", "SHP3012")]
    [InlineData("int[,] a=new int[2,2]; return 0;", "SHP0002")]
    [InlineData("int[][] a=new int[2][]; return 0;", "SHP0002")]
    public void Invalid_array_ownership_and_addresses_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(ArrayCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in int[] a) { a[0]=7; }", "SHP3006")]
    [InlineData("static ref int Bad(ref int[] a,int i) => ref a[i];", "SHP3010")]
    [InlineData("static void Bad(ref int[] a) { int[] b=a; }", "OWN2001")]
    public void Array_function_contracts_are_checked(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(ArrayCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach (var body in new[] {
            "int n=-1; int[] a=new int[n]; return a.Length;",
            "int[] a=new int[0]; return a[0];",
            "int[] a=Make(1); int i=-1; return a[i];",
            "int[] a=Make(1); int i=-2147483648; a[i]=7; return 0;",
            "int[] a=Make(1); return a[a.Length];",
            "Point[] a=new Point[2]; a[2].X=7; return 0;" })
            foreach (var optimize in new[] { false,true }) yield return [body,optimize];
    }

    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Invalid_lengths_and_indices_panic_before_memory_access(string body,bool optimize)
    {
        var compilation=FrontendTests.Compile(ArrayCases.Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        var result=await ProcessRunner.RunAsync(build.ExecutablePath,[]);
        Assert.Equal(70,result.ExitCode);
    }

    [Fact]
    public void Array_layout_and_element_stride_are_part_of_the_checked_target_layout()
    {
        var compilation=FrontendTests.Compile(ArrayCases.Source("Point[] a=new Point[2]; return a.Length;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var array=Assert.IsType<ArrayTypeSymbol>(compilation.Lir!.Functions.SelectMany(f=>f.Slots).First(s=>s.Type is ArrayTypeSymbol).Type);
        Assert.Equal(16,TargetLayout.Get(array).Size);
        Assert.Equal(8,TargetLayout.Get(array).Alignment);
        var owner=compilation.Hir!.Types.Single(t=>t.Name=="Owner");
        Assert.False(owner.IsCopy);
        Assert.Equal(24,TargetLayout.Get(owner).Size);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incorrect_array_handle_layout_is_rejected(bool optimize)
    {
        var compilation=FrontendTests.Compile(ArrayCases.Source("return new int[2].Length;"));
        var ir=compilation.EmitLlvm().Replace("%sharpest.array = type { ptr, i32 }","%sharpest.array = type <{ ptr, i32 }>");
        using var directory=new TestDirectory();
        Assert.Throws<InvalidOperationException>(()=>NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"bad.obj"),optimize,compilation.Lir!.Types));
    }
}
