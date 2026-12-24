using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantTests
{
    [Theory]
    [MemberData(nameof(VariantCases.All), MemberType = typeof(VariantCases))]
    public void Shared_variant_syntax_matches_independent_csharp_reference(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantCases.CSharpAdapter));
    }

    [Theory]
    [MemberData(nameof(VariantCases.All), MemberType = typeof(VariantCases))]
    public void Variants_transfer_only_the_active_payload(string name, string source, int expected, int allocations)
    {
        _ = name;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(VariantCases.Native), MemberType = typeof(VariantCases))]
    public async Task Native_variants_match_independent_execution(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("Option<int> a; return a.IsNone ? 1 : 0;", "", "SHP2001")]
    [InlineData("Option<Leaf> a=Find(1); var b=a; return a.IsSome ? 1 : 0;", "", "OWN2001")]
    [InlineData("Option<Leaf> a=Find(1); var b=a.Unwrap(); return a.IsSome ? 1 : 0;", "", "OWN2001")]
    [InlineData("Option<Leaf> a=Find(1); var b=Option<Leaf>.Some(a.Unwrap()); var c=a.Unwrap(); return 0;", "", "OWN2001")]
    [InlineData("Option<Leaf> a=Find(1); ref Option<Leaf> b=ref a; var c=a.Unwrap(); return b.IsSome ? 1 : 0;", "", "OWN2002")]
    [InlineData("Option<Leaf> a=Find(1); ref readonly Option<Leaf> b=ref a; var c=b.Unwrap(); return 0;", "", "OWN2006")]
    [InlineData("return 0;", "static Leaf Bad(in Option<Leaf> a) => a.Unwrap();", "OWN2006")]
    [InlineData("return 0;", "static Leaf Bad(ref Option<Leaf> a) => a.Unwrap();", "OWN2001")]
    [InlineData("return 0;", "static void Bad(out Option<Leaf> a) { }", "SHP2001")]
    [InlineData("return 0;", "static void Bad(out Option<Leaf> a) { a=Find(1); var b=a.Unwrap(); }", "OWN2001")]
    [InlineData("var a=default(Result<int,bool>); return 0;", "", "SHP3005")]
    [InlineData("var a=Option<int>.Some(true); return 0;", "", "SHP1004")]
    [InlineData("var a=Result<int,bool>.Err(7); return 0;", "", "SHP1004")]
    [InlineData("var a=Option<int>.Some(); return 0;", "", "SHP3019")]
    [InlineData("var a=Option<int>.Some(1,2); return 0;", "", "SHP3019")]
    [InlineData("int a=1; var b=Option<int>.Some(ref a); return 0;", "", "SHP3019")]
    [InlineData("var a=Option<int>.Some(value: 1); return 0;", "", "SHP3019")]
    [InlineData("var a=Option<int>.Ok(1); return 0;", "", "SHP3019")]
    [InlineData("var a=Result<int,bool>.Some(1); return 0;", "", "SHP3019")]
    [InlineData("var a=Result<int,bool>.None; return 0;", "", "SHP3019")]
    [InlineData("var a=Option<int>.None(); return 0;", "", "SHP3019")]
    [InlineData("var a=Option<int>.Some(1); return a.UnwrapErr();", "", "SHP3019")]
    [InlineData("var a=Option<int>.Some(1); return a.Unwrap(1);", "", "SHP3019")]
    [InlineData("var a=Option<int>.Some(1); a.IsSome=false; return 0;", "", "SHP3004")]
    [InlineData("var a=Option<int>.Some(1); ref bool b=ref a.IsSome; return 0;", "", "SHP3008")]
    [InlineData("var a=Option<int>.Some(1); return a.Value;", "", "SHP3003")]
    [InlineData("Option<int,int> a; return 0;", "", "SHP3019")]
    [InlineData("Result<int> a; return 0;", "", "SHP3019")]
    [InlineData("Option<Span<int>> a; return 0;", "", "SHP3019")]
    [InlineData("Result<Option<ReadOnlySpan<int>>,int> a; return 0;", "", "SHP3019")]
    [InlineData("Result<int,bool>[] a=new Result<int,bool>[1]; return 0;", "", "SHP3012")]
    [InlineData("Option<Leaf>[] a={ Find(7) }; Leaf b=a[0].Unwrap(); return 0;", "", "SHP3014")]
    [InlineData("Tree a=new() { Value=1 }; a.Next=Option<Tree>.Some(a); return 0;", "", "OWN2002")]
    [InlineData("var a=Find(1); while(true) { var b=a.Unwrap(); }", "", "OWN2001")]
    [InlineData("var a=Find(1); bool flag=true; if(flag) { var b=a.Unwrap(); } return a.IsSome ? 1 : 0;", "", "OWN2001")]
    public void Invalid_variant_values_and_borrows_are_rejected(string body, string helper, string code)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source(body, helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("struct Bad { public Option<Bad> Next; }")]
    [InlineData("struct Bad { public Result<int,Bad> Next; }")]
    [InlineData("struct Bad { public Option<Other> Next; } struct Other { public Result<int,Bad> Next; }")]
    public void Inline_variant_recursion_is_diagnosed(string declarations)
    {
        var compilation = FrontendTests.Compile(declarations+" static class Program { static int Main() => 0; }");
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3002");
    }

    [WindowsTheory]
    [InlineData("Option<int>.None.Unwrap()", false)]
    [InlineData("Option<int>.None.Unwrap()", true)]
    [InlineData("Option<Leaf>.None.Unwrap().Value", false)]
    [InlineData("Option<Leaf>.None.Unwrap().Value", true)]
    [InlineData("Result<int,bool>.Err(true).Unwrap()", false)]
    [InlineData("Result<int,bool>.Err(true).Unwrap()", true)]
    [InlineData("Result<int,bool>.Ok(1).UnwrapErr() ? 1 : 0", false)]
    [InlineData("Result<int,bool>.Ok(1).UnwrapErr() ? 1 : 0", true)]
    public async Task Wrong_arm_panics_instead_of_reading_inactive_bytes(string expression, bool optimize)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source("return "+expression+";"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incorrect_union_layout_is_rejected_before_optimization(bool optimize)
    {
        var compilation = FrontendTests.Compile("static class Program { static int Main() => Result<int,bool>.Ok(7).Unwrap(); }");
        var original = compilation.EmitLlvm();
        var corrupted = original.Replace("type { i8, i32, [0 x i8] }", "type <{ i8, i32, [0 x i8] }>");
        Assert.NotEqual(original, corrupted);
        using var directory = new TestDirectory();
        var error = Assert.Throws<InvalidOperationException>(() => NativeLlvm.EmitObject(corrupted,
            Path.Combine(directory.Path, "invalid.obj"), optimize, compilation.Lir!.LayoutTypes));
        Assert.Contains("分支布局不一致", error.Message);
    }

    [Fact]
    public void Variant_values_do_not_silently_expand_the_external_abi()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("exports.sp", """
            public static class Api
            {
                public static Option<int> Make(int value) => Option<int>.Some(value);
                public static int Read(Option<int> value) => value.Unwrap();
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("make", "Api.Make")]));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
    }

    [Theory]
    [InlineData("Option<int>", 8, 4, true, true)]
    [InlineData("Option<bool>", 2, 1, true, true)]
    [InlineData("Option<Leaf>", 8, 8, false, true)]
    [InlineData("Option<Owner>", 24, 8, false, true)]
    [InlineData("Result<Leaf,Leaf>", 16, 8, false, false)]
    [InlineData("Result<Owner,Leaf>", 24, 8, false, false)]
    [InlineData("Result<Flags,Numbers>", 12, 4, true, false)]
    [InlineData("Result<Leaf,Wide>", 24, 8, false, false)]
    public void Union_layout_overlaps_the_payload_and_keeps_copy_and_default_contracts(string type, int size, int alignment, bool copy, bool hasDefault)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source("return 0;", "static int Layout("+type+" value) => 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var variant = compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Layout").Symbol.Parameters[0].Type;
        var layout = TargetLayout.Get(variant);
        Assert.Equal(size, layout.Size);
        Assert.Equal(alignment, layout.Alignment);
        Assert.Equal(copy, variant.IsCopy);
        Assert.Equal(hasDefault, variant.HasDefaultValue);
    }
}
