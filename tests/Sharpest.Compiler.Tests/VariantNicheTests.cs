using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantNicheTests
{
    [Theory]
    [InlineData("Option<bool>", 1, 1)]
    [InlineData("Option<Owner>", 16, 8)]
    [InlineData("Result<Owner,Leaf>", 16, 8)]
    [InlineData("Result<Leaf,Owner>", 16, 8)]
    [InlineData("Result<Owner,int>", 16, 8)]
    [InlineData("Result<int,Owner>", 16, 8)]
    [InlineData("Option<Option<bool>>", 1, 1)]
    [InlineData("Option<Option<Leaf>>", 16, 8)]
    [InlineData("Option<Option<Option<Leaf>>>", 16, 8)]
    [InlineData("Option<Flags>", 8, 4)]
    [InlineData("Result<Flags,int>", 8, 4)]
    [InlineData("Result<Flags,Numbers>", 12, 4)]
    [InlineData("Option<Result<Flags,int>>", 8, 4)]
    [InlineData("Option<Result<Leaf,Leaf>>", 16, 8)]
    public void Proven_invalid_scalar_values_avoid_an_extra_tag(string type, int size, int alignment)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source("return 0;", "static int Layout("+type+" value) => 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var symbol = compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Layout").Symbol.Parameters[0].Type;
        var layout = TargetLayout.Get(symbol);
        Assert.Equal(size, layout.Size);
        Assert.Equal(alignment, layout.Alignment);
    }

    [Fact]
    public void Nested_boolean_options_exhaust_the_byte_before_growing()
    {
        TypeSymbol type = TypeSymbol.Bool;
        for (var depth = 1; depth <= 254; depth++)
        {
            type = new VariantTypeSymbol(depth, type, null);
            Assert.Equal(1, TargetLayout.Get(type).Size);
        }
        Assert.Equal(2, TargetLayout.Get(new VariantTypeSymbol(255, type, null)).Size);
    }

    [WindowsTheory]
    [InlineData(254, false)]
    [InlineData(254, true)]
    [InlineData(255, false)]
    [InlineData(255, true)]
    public async Task Nested_byte_boundary_survives_native_transport(int depth, bool optimize)
    {
        var payload = "bool";
        for (var level = 1; level < depth; level++) payload = "Option<"+payload+">";
        var type = "Option<"+payload+">";
        // Exercise the final two sentinel values without requiring hundreds of
        // simultaneously live expression temporaries in a single native frame.
        var source = "static class Program { static int Main() { var a="+type+".Some("+payload+
            ".None); "+type+" b=default; return b.IsNone && a.IsSome && a.Unwrap().IsNone ? 7 : 0; } }";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "nested.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData("Option<bool>.None.Unwrap() ? 1 : 0", false)]
    [InlineData("Option<bool>.None.Unwrap() ? 1 : 0", true)]
    [InlineData("Option<BoolOwner>.None.Unwrap().Child.Value", false)]
    [InlineData("Option<BoolOwner>.None.Unwrap().Child.Value", true)]
    [InlineData("Option<OwnDefaults>.None.Unwrap().Child.Value", false)]
    [InlineData("Option<OwnDefaults>.None.Unwrap().Child.Value", true)]
    [InlineData("Option<Result<Leaf,Leaf>>.None.Unwrap().Unwrap().Value", false)]
    [InlineData("Option<Result<Leaf,Leaf>>.None.Unwrap().Unwrap().Value", true)]
    [InlineData("Reverse(7).UnwrapErr().Child.Value", false)]
    [InlineData("Reverse(7).UnwrapErr().Child.Value", true)]
    [InlineData("Choose(-7).Unwrap().Child.Value", false)]
    [InlineData("Choose(-7).Unwrap().Child.Value", true)]
    public async Task Compressed_wrong_arm_panics(string expression, bool optimize)
    {
        var compilation = FrontendTests.Compile(VariantNicheCases.Source("return "+expression+";"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Compressed_layout_corruption_is_rejected(bool pointer, bool optimize)
    {
        var source = pointer ? VariantCases.Source("var a=Option<Owner>.Some(Own(7)); return 7;")
            : "static class Program { static int Main() => Option<bool>.None.IsNone ? 7 : 0; }";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var original = compilation.EmitLlvm();
        var corrupted = pointer ? original.Replace("type { ptr, [8 x i8] }", "type { ptr, [9 x i8] }")
            : original.Replace("type { i8, [0 x i8] }", "type { i8, [1 x i8] }");
        Assert.NotEqual(original, corrupted);
        using var directory = new TestDirectory();
        var error = Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(corrupted,
            Path.Combine(directory.Path, "invalid.obj"), optimize, compilation.Lir!.LayoutTypes));
        Assert.Contains("分支布局不一致", error.Message);
    }
}
