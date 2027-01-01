using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FieldDropStateTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class R:IDisposable{public int Tag=7;public void Dispose(){if(Tag!=7)_=Program.Crash();}}"+
        "struct Pair{public R? First;public R? Second;public int Tag;}class Box{public R? Item;}"+types+
        "static class Program{public static int Crash(){int zero=0;return 1/zero;}"+
        "static void Fill(out R? value){value=new R();}static void Tag(out int value){value=7;}"+
        "static R? Exchange(ref R? value,R? replacement){R? old=value;value=replacement;return old;}"+
        methods+"public static int Main(){"+body+"}}";

    [Theory]
    [InlineData("Pair pair=new(){First=new R(),Second=new R()};R? first=pair.First;R? second=pair.Second;first?.Dispose();second?.Dispose();return 7;", 0, 2)]
    [InlineData("Pair pair=new(){First=new R()};R? first=pair.First;first?.Dispose();return 7;", 0, 1)]
    [InlineData("Pair pair=new(){First=new R(),Second=new R()};R? first=pair.First;first?.Dispose();return 7;", 1, 2)]
    [InlineData("Pair pair;pair.Tag=7;return pair.Tag;", 0, 0)]
    [InlineData("Pair pair;Tag(out pair.Tag);return pair.Tag;", 0, 0)]
    public void Aggregate_cleanup_depends_on_remaining_owned_fields(string body, int drops, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        CheckResources(compilation, allocations);
        Assert.Equal(drops, Calls(MainIr(compilation), "@sharpest_drop_type"+compilation.Hir!.Types.Single(type => type.Name == "Pair").Id+"("));
    }

    [Theory]
    [InlineData("Pair pair=new(){First=new R()};R? old=pair.First;pair.First=new R();old?.Dispose();return 7;", 1, 2)]
    [InlineData("Pair pair=new(){First=new R()};pair.First=null;return 7;", 1, 1)]
    [InlineData("Pair pair;Fill(out pair.First);return 7;", 0, 1)]
    [InlineData("Pair pair=new(){First=new R()};R? old=pair.First;Fill(out pair.First);old?.Dispose();return 7;", 1, 2)]
    public void Field_overwrites_and_out_calls_skip_only_empty_old_values(string body, int variantDrops, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        CheckResources(compilation, allocations);
        Assert.Equal(variantDrops, Calls(MainIr(compilation), "@sharpest_drop_variant"));
    }

    [Fact]
    public void A_class_allocation_is_still_released_after_its_field_is_moved()
    {
        var compilation = FrontendTests.Compile(Source("Box box=new(){Item=new R()};R? item=box.Item;item?.Dispose();return 7;"));
        CheckResources(compilation, 2, 1);
        Assert.Equal(1, Calls(MainIr(compilation), "@sharpest_drop_type"+compilation.Hir!.Types.Single(type => type.Name == "Box").Id+"("));
    }

    [Fact]
    public void Nested_struct_fields_can_all_become_empty()
    {
        var compilation = FrontendTests.Compile(Source(
            "Nest nest=new(){Value=new(){First=new R(),Second=new R()}};"+
            "R? first=nest.Value.First;R? second=nest.Value.Second;first?.Dispose();second?.Dispose();return 7;",
            types:"struct Nest{public Pair Value;}"));
        CheckResources(compilation, 2);
        Assert.Equal(0, Calls(MainIr(compilation), "@sharpest_drop_type"+compilation.Hir!.Types.Single(type => type.Name == "Nest").Id+"("));
    }

    [Theory]
    [InlineData("Pair pair;for(int i=0;i<3;i++){Fill(out pair.First);R? item=pair.First;item?.Dispose();}return 7;", 0, 3)]
    [InlineData("Pair pair=new(){First=new R()};for(int i=0;i<3;i++){R? old=pair.First;Fill(out pair.First);old?.Dispose();}return 7;", 1, 4)]
    public void Loop_backedges_preserve_only_potentially_owned_fields(string body, int drops, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        CheckResources(compilation, allocations);
        Assert.Equal(drops, Calls(MainIr(compilation), "@sharpest_drop_type"+compilation.Hir!.Types.Single(type => type.Name == "Pair").Id+"("));
    }

    [Fact]
    public void Branch_restoration_keeps_the_required_join_cleanup()
    {
        var compilation = FrontendTests.Compile(Source("Work(true);Work(false);return 7;",
            "static void Work(bool refill){Pair pair=new(){First=new R()};R? old=pair.First;old?.Dispose();"+
            "if(refill)pair.First=new R();else pair.First=null;}"));
        CheckResources(compilation, 3);
        var work = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Work");
        Assert.Equal(1, Calls(Function(compilation.EmitLlvm(), work.Symbol.Id),
            "@sharpest_drop_type"+compilation.Hir!.Types.Single(type => type.Name == "Pair").Id+"("));
    }

    [Fact]
    public void Moving_an_opaque_class_field_preserves_unknown_nested_resources()
    {
        var compilation = FrontendTests.Compile(Source(
            "Envelope source=Make();Envelope target=source;target.Value.Item=new R();return 7;",
            "static Envelope Make(){return new(){Value=new(){Item=new R()}};}", "struct Envelope{public Box Value;}"));
        CheckResources(compilation, 3, 2);
        Assert.Equal(1, Calls(MainIr(compilation), "@sharpest_drop_variant"));
    }

    [Fact]
    public void Borrowed_storage_restored_after_a_move_has_no_old_value_to_drop()
    {
        var compilation = FrontendTests.Compile(Source("R? value=new R();R? old=Exchange(ref value,new R());old?.Dispose();return 7;"));
        CheckResources(compilation, 2);
        var exchange = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Exchange");
        Assert.Equal(0, Calls(Function(compilation.EmitLlvm(), exchange.Symbol.Id), "@sharpest_drop_variant"));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_field_restoration_and_conditional_aliases_keep_required_hooks(bool panic)
    {
        var compilation = FrontendTests.Compile(Source(panic
            ? "Pair pair=new(){First=new R(),Second=new R(){Tag=0}};ref R? selected=ref(Choose()?ref pair.First:ref pair.Second);R? old=selected;selected=null;old?.Dispose();return 7;"
            : "Pair pair=new(){First=new R()};R? old=pair.First;Fill(out pair.First);old?.Dispose();R? second=pair.First;pair.First=null;second?.Dispose();Box box=new(){Item=new R()};R? item=box.Item;item?.Dispose();return 7;",
            "static bool Choose()=>true;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "field-drop-state.exe"), optimize:panic);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }

    private static void CheckResources(Compilation compilation, int allocations, int? disposals = null)
    {
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(disposals ?? allocations, result.Events.Count(value => value.StartsWith("dispose:")));
    }

    private static string MainIr(Compilation compilation) => Function(compilation.EmitLlvm(), compilation.Lir!.EntryPoint!.Id);
    private static string Function(string ir, int id)
    {
        var start = ir.IndexOf($" @s{id}(", StringComparison.Ordinal);
        return ir[ir.LastIndexOf("define internal ", start, StringComparison.Ordinal)..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
    }
    private static int Calls(string body, string target) => body.Split('\n').Count(line => line.Contains("call void "+target, StringComparison.Ordinal));
}
