using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OutParameterTests
{
    [Theory]
    [MemberData(nameof(OutParameterCases.All), MemberType = typeof(OutParameterCases))]
    public void Out_values_match_csharp_and_independent_resource_execution(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(OutParameterCases.Native), MemberType = typeof(OutParameterCases))]
    public async Task Native_out_values_match_reference(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, []);
        Assert.Equal(expected, result.ExitCode);
        Assert.Empty(result.StandardError);
    }

    [Theory]
    [InlineData("int x; Bad(out x); return x;", "static void Bad(out int x) { }", "SHP2001")]
    [InlineData("int x; Bad(out x); return x;", "static void Bad(out int x) { x++; }", "SHP2001")]
    [InlineData("int x; Bad(out x); return x;", "static void Bad(out int x) { x=x+1; }", "SHP2001")]
    [InlineData("int x; Bad(out x); return x;", "static void Bad(out int x) { Set(out x,x); }", "SHP2001")]
    [InlineData("int x; Set(out x,x); return x;", "", "SHP2001")]
    [InlineData("int x; bool ok=false && TryDouble(1,out x); return x;", "", "SHP2001")]
    [InlineData("int x; Bad(out x,0); return x;", "static void Bad(out int x,int n) { if(n>0) x=1; }", "SHP2001")]
    [InlineData("int x; Bad(out x,0); return x;", "static void Bad(out int x,int n) { while(n>0) { x=n; n--; } }", "SHP2001")]
    [InlineData("int x; Bad(out x); return x;", "static void Bad(out int x) { Ref(ref x); } static void Ref(ref int x) { x=1; }", "SHP2001")]
    [InlineData("Point p; Bad(out p); return 0;", "static void Bad(out Point p) { p.X=1; }", "SHP2001")]
    [InlineData("Leaf x; Bad(out x); return 0;", "static void Bad(out Leaf x) { x.Value=1; }", "SHP2001")]
    [InlineData("Leaf x; Bad(out x); return 0;", "static void Bad(out Leaf x) { x=New(1); Leaf moved=x; }", "OWN2001")]
    [InlineData("Owner x; Bad(out x); return 0;", "static void Bad(out Owner x) { x.Left=New(1); x.Tag=2; }", "SHP2001")]
    [InlineData("Leaf x; Set(out x.Value,7); return 0;", "", "SHP2001")]
    [InlineData("int x=1; Set(ref x,7); return x;", "", "SHP1004")]
    [InlineData("int x=1; Set(x,7); return x;", "", "SHP1004")]
    [InlineData("Set(out 1,7); return 0;", "", "SHP3004")]
    [InlineData("int x=1; SetTwo(out x,out x,7); return x;", "", "OWN2002")]
    [InlineData("int x=1; Set(out x,x=2); return x;", "", "OWN2002")]
    [InlineData("int x=1; ref int r=ref x; Set(out x,7); return r;", "", "OWN2002")]
    [InlineData("int[] a={ 1,2 }; SetTwo(out a[0],out a[1],7); return 0;", "", "OWN2002")]
    [InlineData("Leaf x=New(1); Make(out x,Change(ref x)); return x.Value;", "static int Change(ref Leaf x) { x=New(2); return 3; }", "OWN2002")]
    [InlineData("Holder h=NewHolder(1); Bad(out h,out h.Child); return 0;", "static void Bad(out Holder h,out Leaf child) { h=NewHolder(2); child=New(3); }", "OWN2002")]
    [InlineData("Leaf x=New(1); Bad(in x,out x); return 0;", "static void Bad(in Leaf read,out Leaf write) { write=New(2); }", "OWN2002")]
    [InlineData("Leaf x=New(1); Bad(in x); return 0;", "static void Bad(in Leaf x) { Make(out x,7); }", "SHP3006")]
    [InlineData("int[] a={ 1 }; ReadOnlySpan<int> s=a; Set(out s[0],7); return 0;", "", "SHP3006")]
    [InlineData("return 0;", "static void Bad(out Span<int> x) { }", "SHP3013")]
    [InlineData("return 0;", "static ref int Bad(out int x) { x=1; return ref x; }", "SHP3010")]
    public void Invalid_output_initialization_and_aliases_are_rejected(string body, string helper, string code)
    {
        var compilation = FrontendTests.Compile(OutParameterCases.Source(body, helper));
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Output_invalidates_the_callers_integer_range_before_division(bool optimize)
    {
        var compilation = FrontendTests.Compile(OutParameterCases.Source("int x=7; Set(out x,-2147483648); return x/-1;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "overflow.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Fact]
    public void Output_parameters_use_the_explicit_copyout_native_abi()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("exports.sp",
            "public static class Api { public static void Fill(out int value) { value=7; } }"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        string ir = compilation.EmitLibraryLlvm([new("fill", "Api.Fill")]);
        Assert.Contains("define void @sharpest_export_fill(ptr %a0)", ir);
        Assert.Contains("store i32 %a0_value, ptr %a0, align 4", ir);
    }
}
